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

    /// <summary>
    /// Converts the parity setting of the software to the type used by System.IO.Ports.
    /// </summary>
    /// <returns>The matching System.IO.Ports parity.</returns>
    /// <param name="parity">The parity from the settings.</param>
    /// <Exceptions>
    /// ArgumentException when the value is not a known parity.
    /// </Exceptions>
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

    /// <summary>
    /// Converts the stop bits setting of the software to the type used by System.IO.Ports.
    /// </summary>
    /// <returns>The matching System.IO.Ports stop bits.</returns>
    /// <param name="stopBits">The stop bits from the settings.</param>
    /// <Exceptions>
    /// ArgumentException when the value is not known stop bits.
    /// </Exceptions>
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

    /// <summary>
    /// Releases a port object that could not be opened.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="port">The port to dispose; may be null, then nothing happens.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    /// <remarks>
    /// An error while disposing is ignored, because nothing more can be done for a port that never opened.
    /// </remarks>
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

    /// <summary>
    /// Handles the DataReceived event of the port: reads the text, cuts it into lines and raises LineReceived for each line.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="sender">The serial port that raised the event.</param>
    /// <param name="e">The event data; not used.</param>
    /// <Exceptions>
    /// None. A read error that means the port was lost is handled as a lost connection.
    /// </Exceptions>
    /// <remarks>
    /// The event runs on a thread of the driver. The receive lock keeps the
    /// lines in order, and LineReceived is raised while it is held, so the
    /// handlers must be short.
    /// </remarks>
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

    /// <summary>
    /// Handles the ErrorReceived event of the port by writing a warning to the log.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="sender">The serial port that raised the event; not used.</param>
    /// <param name="e">The event data with the kind of error, such as parity or framing.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    /// <remarks>
    /// The connection stays open; the error is only logged.
    /// </remarks>
    private void OnErrorReceived(object sender, SerialErrorReceivedEventArgs e)
    {
        _logger.Warning("The serial driver reported {Error}.", e.EventType);
    }

    /// <summary>
    /// Deals with a port that stopped working: logs it, closes the port and raises ConnectionLost once.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="cause">The exception that showed the loss.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    /// <remarks>
    /// ConnectionLost is raised only when this call closed an open port, so a
    /// loss that is seen by the reader and the writer together is reported once.
    /// </remarks>
    private void HandleLoss(Exception cause)
    {
        _logger.Warning(cause, "The serial connection was lost.");
        if (Close("connection lost"))
        {
            ConnectionLost?.Invoke("The connection to the device was lost.");
        }
    }

    /// <summary>
    /// Closes the port and releases it. Does nothing when no port is held.
    /// </summary>
    /// <returns>True when a port was open and has now been closed.</returns>
    /// <param name="reason">Why the port is closed, for the log.</param>
    /// <Exceptions>
    /// None. An error while closing is logged at Debug level.
    /// </Exceptions>
    /// <remarks>
    /// The port field is cleared under the state lock first, so only one
    /// caller can close a given port. The event handlers are removed before closing.
    /// </remarks>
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
