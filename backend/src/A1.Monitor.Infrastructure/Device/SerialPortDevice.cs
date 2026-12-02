using System.IO.Ports;
using System.Text;
using A1.Monitor.Core.Device;
using A1.Monitor.Core.Settings;
using Serilog;
using CoreParity = A1.Monitor.Core.Settings.Parity;
using CoreStopBits = A1.Monitor.Core.Settings.StopBits;
using PortParity = System.IO.Ports.Parity;
using PortStopBits = System.IO.Ports.StopBits;

namespace A1.Monitor.Infrastructure.Device;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The real serial connection, built on System.IO.Ports.SerialPort.
/// </summary>
/// <remarks>
/// Sends each line followed by CR. Received text is cut into lines by a
/// LineAssembler (the simulator ends replies with CR CR LF). A write error
/// means the port was lost (for example the USB cable was pulled): the port is
/// closed and ConnectionLost is raised, and the application keeps running.
/// Parity or framing errors reported by the driver are logged only. The port
/// is always closed on Disconnect and Dispose, so it is released at shutdown.
/// Serial traffic is logged at Debug level.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class SerialPortDevice : ISerialDevice
{
    private const string Terminator = "\r";

    private readonly ILogger _logger;
    private readonly object _stateLock = new();
    private readonly object _receiveLock = new();
    private readonly LineAssembler _assembler = new();
    private SerialPort? _port;

    /// <summary>
    /// Creates a device that is not connected yet.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="logger">The Serilog logger.</param>
    /// <Exceptions>
    /// ArgumentNullException when the logger is null.
    /// </Exceptions>
    public SerialPortDevice(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger.ForContext<SerialPortDevice>();
    }

    /// <inheritdoc />
    public event Action<string>? LineReceived;

    /// <inheritdoc />
    public event Action<string>? ConnectionLost;

    /// <inheritdoc />
    public bool IsConnected
    {
        get
        {
            lock (_stateLock)
            {
                return _port is { IsOpen: true };
            }
        }
    }

    /// <inheritdoc />
    public Task ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(settings.PortName))
        {
            throw new DeviceException("Please choose a COM port first.");
        }

        lock (_stateLock)
        {
            if (_port is not null)
            {
                throw new InvalidOperationException("The serial port is already open.");
            }
        }

        SerialPort? port = null;
        try
        {
            port = new SerialPort(
                settings.PortName,
                settings.BaudRate,
                MapParity(settings.Parity),
                settings.DataBits,
                MapStopBits(settings.StopBits))
            {
                Encoding = Encoding.ASCII,
                ReadTimeout = 500,
                WriteTimeout = 1000,
                NewLine = Terminator,
            };
            port.DataReceived += OnDataReceived;
            port.ErrorReceived += OnErrorReceived;
            port.Open();
            port.DiscardInBuffer();
        }
        catch (UnauthorizedAccessException ex)
        {
            Discard(port);
            _logger.Warning(ex, "Access to {Port} was denied.", settings.PortName);
            throw new DeviceException($"The port {settings.PortName} is in use by another program, or access was denied.", ex);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException)
        {
            Discard(port);
            _logger.Warning(ex, "The port {Port} could not be opened.", settings.PortName);
            throw new DeviceException($"The port {settings.PortName} could not be opened. Please check that it exists and that the settings are right.", ex);
        }

        lock (_receiveLock)
        {
            _assembler.Reset();
        }

        lock (_stateLock)
        {
            _port = port;
        }

        _logger.Information(
            "Serial port {Port} opened at {Baud} baud, {Bits} data bits, parity {Parity}, stop bits {Stop}.",
            settings.PortName,
            settings.BaudRate,
            settings.DataBits,
            settings.Parity,
            settings.StopBits);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DisconnectAsync()
    {
        Close("disconnect requested");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task SendLineAsync(string line, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(line);
        cancellationToken.ThrowIfCancellationRequested();

        SerialPort? port;
        lock (_stateLock)
        {
            port = _port;
        }

        if (port is null || !port.IsOpen)
        {
            throw new DeviceNotConnectedException();
        }

        try
        {
            _logger.Debug("Serial send: {Line}", line);
            port.Write(line + Terminator);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException or UnauthorizedAccessException)
        {
            HandleLoss(ex);
            throw new DeviceException("The connection to the device was lost.", ex);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Close("disposed");
    }

    private static PortParity MapParity(CoreParity parity)
    {
        return parity switch
        {
            CoreParity.None => PortParity.None,
            CoreParity.Odd => PortParity.Odd,
            CoreParity.Even => PortParity.Even,
            CoreParity.Mark => PortParity.Mark,
            CoreParity.Space => PortParity.Space,
            _ => throw new ArgumentException("Unknown parity.", nameof(parity)),
        };
    }

    private static PortStopBits MapStopBits(CoreStopBits stopBits)
    {
        return stopBits switch
        {
            CoreStopBits.One => PortStopBits.One,
            CoreStopBits.OnePointFive => PortStopBits.OnePointFive,
            CoreStopBits.Two => PortStopBits.Two,
            _ => throw new ArgumentException("Unknown stop bits.", nameof(stopBits)),
        };
    }

    private static void Discard(SerialPort? port)
    {
        if (port is null)
        {
            return;
        }

        try
        {
            port.Dispose();
        }
        catch (Exception)
        {
            // Nothing more can be done for a port that never opened.
        }
    }

    private void OnDataReceived(object sender, SerialDataReceivedEventArgs e)
    {
        try
        {
            if (sender is not SerialPort port || !port.IsOpen)
            {
                return;
            }

            lock (_receiveLock)
            {
                var text = port.ReadExisting();
                foreach (var line in _assembler.Append(text))
                {
                    _logger.Debug("Serial receive: {Line}", line);
                    LineReceived?.Invoke(line);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            HandleLoss(ex);
        }
    }

    private void OnErrorReceived(object sender, SerialErrorReceivedEventArgs e)
    {
        _logger.Warning("The serial driver reported {Error}.", e.EventType);
    }

    private void HandleLoss(Exception cause)
    {
        _logger.Warning(cause, "The serial connection was lost.");
        if (Close("connection lost"))
        {
            ConnectionLost?.Invoke("The connection to the device was lost.");
        }
    }

    // Returns true when a port was open and has now been closed.
    private bool Close(string reason)
    {
        SerialPort? port;
        lock (_stateLock)
        {
            port = _port;
            _port = null;
        }

        if (port is null)
        {
            return false;
        }

        port.DataReceived -= OnDataReceived;
        port.ErrorReceived -= OnErrorReceived;
        try
        {
            if (port.IsOpen)
            {
                port.Close();
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            _logger.Debug(ex, "Closing the serial port failed.");
        }
        finally
        {
            port.Dispose();
        }

        _logger.Information("Serial port closed ({Reason}).", reason);
        return true;
    }
}
