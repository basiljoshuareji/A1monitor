using A1.Monitor.Core.Device;
using A1.Monitor.Core.Errors;
using A1.Monitor.Core.Live;
using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;
using Serilog;
using Serilog.Events;

namespace A1.Monitor.Infrastructure.Services;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Owns the connection to the device: connect, disconnect, mode, simulation
/// input and the reading of temperature and pressure.
/// </summary>
/// <remarks>
/// Depends only on ISerialDevice and IDeviceProtocol, so a test double and the real
/// port are interchangeable. The device is polled and never pushes readings,
/// so there is exactly one command in flight at a time (a SemaphoreSlim). The
/// reply to a command is the next ACK or RSP line, and every wait has a
/// timeout (default 1 s; the simulator answers in about 0.1 s). Lines that
/// cannot be understood, or that arrive with no command waiting, are logged and
/// dropped. NOTIFY lines are logged and ignored, because alarms are decided in
/// the backend only. On connect the device's real mode wins (FR-MODE-02).
/// Thresholds are never sent to the device. Every failure becomes a
/// DeviceException with a friendly message. The Disconnected event is raised
/// after a disconnect or a lost connection so alarms can be closed.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class DeviceSessionService : IDisposable
{
    private readonly ISerialDevice _device;
    private readonly IDeviceProtocol _protocol;
    private readonly SettingsService _settings;
    private readonly ILiveNotifier _notifier;
    private readonly ILogger _logger;
    private readonly TimeSpan _replyTimeout;

    // Its most important rule is that there is exactly one command in flight.
    private readonly SemaphoreSlim _exchangeLock = new(1, 1);
    private readonly object _stateLock = new();
    private TaskCompletionSource<DeviceMessage>? _pending;
    private ConnectionStatus _status = ConnectionStatus.Initial;
    private SimulationValues? _heldSimulation;

    /// <summary>
    /// Creates the session. Nothing is opened until ConnectAsync is called.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="device">The serial device (the real port, or a test double).</param>
    /// <param name="protocol">The protocol that builds commands and parses replies.</param>
    /// <param name="settings">The settings service.</param>
    /// <param name="notifier">Sends live events to the UI.</param>
    /// <param name="logger">The Serilog logger.</param>
    /// <param name="replyTimeout">How long to wait for a reply; null uses 1 second.</param>
    /// <Exceptions>
    /// ArgumentNullException when an argument is null.
    /// </Exceptions>
    public DeviceSessionService(
        ISerialDevice device,
        IDeviceProtocol protocol,
        SettingsService settings,
        ILiveNotifier notifier,
        ILogger logger,
        TimeSpan? replyTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(protocol);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(notifier);
        ArgumentNullException.ThrowIfNull(logger);

        _device = device;
        _protocol = protocol;
        _settings = settings;
        _notifier = notifier;
        _logger = logger.ForContext<DeviceSessionService>();
        _replyTimeout = replyTimeout ?? TimeSpan.FromSeconds(1);

        _device.LineReceived += OnLineReceived;
        _device.ConnectionLost += OnConnectionLost;
    }

    /// <summary>Raised after a disconnect or a lost connection; handlers finish before DisconnectAsync returns.</summary>
    public event Func<Task>? Disconnected;

    /// <summary>Raised when the device stops answering while the port stays open; handlers finish before MarkDeviceSilentAsync returns.</summary>
    public event Func<Task>? DeviceStoppedAnswering;

    /// <summary>The current connection status.</summary>
    public ConnectionStatus Status
    {
        get
        {
            lock (_stateLock)
            {
                return _status;
            }
        }
    }

    /// <summary>
    /// The manual values the user sent, held until the device leaves Simulation mode (FR-SIM-01); null when none.
    /// </summary>
    /// <remarks>
    /// Cleared whenever the status changes to a mode other than Simulation (switch to Runtime, disconnect, lost
    /// connection, a new connect), so an old value is never reused.
    /// </remarks>
    public SimulationValues? HeldSimulation
    {
        get
        {
            lock (_stateLock)
            {
                return _status.Mode == DeviceMode.Simulation ? _heldSimulation : null;
            }
        }
    }

    /// <summary>
    /// Opens the connection and makes sure the device runs in Runtime mode (FR-CONN-03, FR-MODE-02).
    /// </summary>
    /// <returns>A task that finishes when the device has answered.</returns>
    /// <param name="requested">The port parameters; null uses the saved ones.</param>
    /// <param name="cancellationToken">Cancels the attempt.</param>
    /// <Exceptions>
    /// RequestValidationException for bad parameters. DeviceException when the port cannot be opened or the device does not answer.
    /// </Exceptions>
    /// <remarks>
    /// The parameters are saved to settings.json only after the device
    /// answered, so a wrong port is not remembered. Runtime is the mode after every connect: the
    /// device's mode is read with get mode, and when the device is still in Simulation mode from
    /// an earlier session it is switched back to Runtime in the same exchange. If that command
    /// fails, the connect fails like any other device error.
    /// </remarks>
    public async Task ConnectAsync(ConnectionSettings? requested, CancellationToken cancellationToken = default)
    {
        var connection = requested ?? _settings.Current.Connection;
        var check = SettingsValidator.ValidateConnection(connection);
        if (!check.IsValid)
        {
            throw new RequestValidationException(check.Errors);
        }

        await _exchangeLock.WaitAsync(cancellationToken);
        DeviceMode mode;
        try
        {
            if (Status.State == ConnectionState.Connected)
            {
                throw new DeviceException("The device is already connected.");
            }

            SetStatus(ConnectionState.Connecting, DeviceMode.Unknown, connection.PortName, null);
            await PublishStatusAsync();

            try
            {
                await _device.ConnectAsync(connection, cancellationToken);
                mode = await ReadModeAndEnsureRuntimeUnlockedAsync(cancellationToken);
            }
            catch (DeviceException ex)
            {
                await _device.DisconnectAsync();
                SetStatus(ConnectionState.Error, DeviceMode.Unknown, connection.PortName, ex.Message);
                await PublishStatusAsync();
                throw;
            }
            catch (InvalidOperationException ex)
            {
                _logger.Warning(ex, "Connect failed.");
                await _device.DisconnectAsync();
                var friendly = new DeviceException("The device could not be connected.", ex);
                SetStatus(ConnectionState.Error, DeviceMode.Unknown, connection.PortName, friendly.Message);
                await PublishStatusAsync();
                throw friendly;
            }
            catch (OperationCanceledException)
            {
                await _device.DisconnectAsync();
                SetStatus(ConnectionState.Disconnected, DeviceMode.Unknown, connection.PortName, null);
                await PublishStatusAsync();
                throw;
            }

            _settings.UpdateConnection(connection);
            _settings.RememberMode(mode);
            SetStatus(ConnectionState.Connected, mode, connection.PortName, null);
        }
        finally
        {
            _exchangeLock.Release();
        }

        _logger.Information("Connected to {Port}; the device runs in {Mode} mode.", connection.PortName, mode);
        await PublishStatusAsync();
        await _notifier.ModeChangedAsync(mode);
    }

    /// <summary>
    /// Closes the connection and releases the port (FR-CONN-03).
    /// </summary>
    /// <returns>A task that finishes when the port is released. Safe to call when not connected.</returns>
    /// <param name="cancellationToken">Cancels the wait for a running command.</param>
    /// <Exceptions>
    /// None for a normal disconnect.
    /// </Exceptions>
    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await _exchangeLock.WaitAsync(cancellationToken);
        bool wasOpen;
        bool changed;
        try
        {
            var before = Status.State;
            wasOpen = before is ConnectionState.Connected or ConnectionState.Connecting;
            changed = before != ConnectionState.Disconnected;
            await _device.DisconnectAsync();
            SetStatus(ConnectionState.Disconnected, DeviceMode.Unknown, Status.PortName, null);
        }
        finally
        {
            _exchangeLock.Release();
        }

        if (changed)
        {
            _logger.Information("Disconnected.");
            await PublishStatusAsync();
        }

        if (wasOpen)
        {
            await RaiseDisconnectedAsync();
        }
    }

    /// <summary>
    /// Marks the device as not answering while the port stays open, for example when the simulator was disconnected on its side.
    /// </summary>
    /// <returns>A task that finishes when the browsers know and the DeviceStoppedAnswering handlers have run. Does nothing when not connected or already marked.</returns>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    /// <remarks>
    /// The connection itself is kept (the port stays open and Disconnect still works), but the status says that the
    /// device does not answer, so the UI shows DISCONNECTED. The real mode is not known any more, so it becomes Unknown
    /// (this also drops the held simulation values). A virtual port pair or a cable that is still plugged in gives no
    /// error when the other end goes away, so the acquisition loop calls this after several timeouts in a row (refusals and unclear lines do not count)
    /// and then probes with TryRestoreDeviceAsync. The check and the change happen under the state lock, so a disconnect or a lost
    /// connection that finished first is never overwritten.
    /// </remarks>
    public async Task MarkDeviceSilentAsync()
    {
        // The check and the change are one step under the state lock. A disconnect or a lost connection that finishes
        // in between would otherwise be overwritten by Connected, and the loop would probe a closed port.
        lock (_stateLock)
        {
            var before = _status;
            if (before.State != ConnectionState.Connected || !before.DeviceAnswering)
            {
                return;
            }

            SetStatus(ConnectionState.Connected, DeviceMode.Unknown, before.PortName, "The device is not answering. Waiting for it to come back.", deviceAnswering: false);
        }

        _logger.Warning("The device stopped answering; waiting for it to come back.");
        await PublishStatusAsync(); // pushs connectionState over SingalR. The browser then shoes Disconnected
        await RaiseAsync(DeviceStoppedAnswering);
    }

    /// <summary>
    /// Checks whether a device that stopped answering is back, and if so takes up the connection again.
    /// </summary>
    /// <returns>True when the device answers (or never stopped); false when it is still silent or the connection is not open.</returns>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <Exceptions>
    /// None for a silent device; OperationCanceledException when cancelled.
    /// </Exceptions>
    /// <remarks>
    /// The probe is the same handshake as a connect: get mode, and when the device is in Simulation mode it is switched
    /// to Runtime (Runtime is the mode after every connect). On success the status says that the device answers, the
    /// mode is remembered and the browsers are told, so the UI shows CONNECTED again. A failure is not logged above
    /// Debug level, because the loop probes once per cycle for as long as the device is silent.
    /// </remarks>
    public async Task<bool> TryRestoreDeviceAsync(CancellationToken cancellationToken = default)
    {
        DeviceMode mode;
        await _exchangeLock.WaitAsync(cancellationToken);
        try
        {
            var before = Status;
            if (before.State != ConnectionState.Connected)
            {
                return false;
            }

            if (before.DeviceAnswering)
            {
                return true;
            }
            // tries get mode command, if it returns the device is back online. every second
            try
            {
                mode = await ReadModeAndEnsureRuntimeUnlockedAsync(cancellationToken);
            }
            catch (DeviceException ex)
            {
                _logger.Debug("The device still does not answer: {Message}", ex.Message);
                return false;
            }

            SetStatus(ConnectionState.Connected, mode, before.PortName, null);
        }
        finally
        {
            _exchangeLock.Release();
        }

        _settings.RememberMode(mode);
        _logger.Information("The device answers again; it runs in {Mode} mode.", mode);
        await PublishStatusAsync();
        await _notifier.ModeChangedAsync(mode);
        return true;
    }

    /// <summary>
    /// Sets the device mode and reads it back (FR-MODE-01).
    /// </summary>
    /// <returns>A task that finishes when the device confirmed the new mode.</returns>
    /// <param name="mode">Runtime or Simulation.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <Exceptions>
    /// RequestValidationException for any other mode. DeviceException when not connected or the device refuses.
    /// </Exceptions>
    public async Task SetModeAsync(DeviceMode mode, CancellationToken cancellationToken = default)
    {
        if (mode is not (DeviceMode.Runtime or DeviceMode.Simulation))
        {
            throw new RequestValidationException("The mode must be Runtime or Simulation.");
        }

        DeviceMode confirmed;
        await _exchangeLock.WaitAsync(cancellationToken);
        try
        {
            EnsureConnected();
            EnsureDeviceAnswering();
            await ExpectAckUnlockedAsync(_protocol.FormatSetMode(mode), cancellationToken);
            confirmed = await ReadModeUnlockedAsync(cancellationToken);
            SetStatus(ConnectionState.Connected, confirmed, Status.PortName, null);
        }
        finally
        {
            _exchangeLock.Release();
        }

        _settings.RememberMode(confirmed);
        _logger.Information("The device is now in {Mode} mode.", confirmed);
        await PublishStatusAsync();
        await _notifier.ModeChangedAsync(confirmed);
    }

    /// <summary>
    /// Sends a manual temperature and pressure in Simulation mode (FR-SIM-01, FR-SIM-02).
    /// </summary>
    /// <returns>A task that finishes when the device accepted both values.</returns>
    /// <param name="temperature">The temperature in degrees Celsius.</param>
    /// <param name="pressure">The pressure in mbar.</param>
    /// <param name="cancellationToken">Cancels the commands.</param>
    /// <Exceptions>
    /// RequestValidationException when a value is outside the sensor range. DeviceRejectedException (status 3) when
    /// the device is not in Simulation mode. DeviceException when not connected or the device refuses.
    /// </Exceptions>
    public async Task SendSimulationInputAsync(double temperature, double pressure, CancellationToken cancellationToken = default)
    {
        //It checks the values, sends them to the device over the serial port, and remembers them for later.
        var errors = new List<string>();
        errors.AddRange(SettingsValidator.ValidateSimulationTemperature(temperature).Errors);
        errors.AddRange(SettingsValidator.ValidateSimulationPressure(pressure).Errors);
        if (errors.Count > 0)
        {
            throw new RequestValidationException(errors);
        }

        await _exchangeLock.WaitAsync(cancellationToken); //allows only one serial conversation at a time.
        try
        {
            EnsureConnected();
            EnsureDeviceAnswering();
            if (Status.Mode != DeviceMode.Simulation)
            {
                throw new DeviceRejectedException(3);
            }

            // sends two serial commands
            await ExpectAckUnlockedAsync(_protocol.FormatSetTemperature(temperature), cancellationToken);
            await ExpectAckUnlockedAsync(_protocol.FormatSetPressure(pressure), cancellationToken);

            // Held only after the device accepted both values; a refused or failed send keeps the old value.
            lock (_stateLock)
            {
                _heldSimulation = new SimulationValues(temperature, pressure);
            }
        }
        finally
        {
            _exchangeLock.Release();
        }
    }

    /// <summary>
    /// Reads the temperature and the pressure with two commands (FR-ACQ-01).
    /// </summary>
    /// <returns>The temperature in degrees Celsius and the pressure in mbar.</returns>
    /// <param name="cancellationToken">Cancels the commands.</param>
    /// <Exceptions>
    /// DeviceNotConnectedException, DeviceTimeoutException, DeviceRejectedException, DeviceUnitException
    /// (a reading in a unit other than C or mbar) or DeviceProtocolException.
    /// </Exceptions>
    public async Task<(double Temperature, double Pressure)> ReadValuesAsync(CancellationToken cancellationToken = default)
    {
        await _exchangeLock.WaitAsync(cancellationToken);
        try
        {
            EnsureConnected();

            var temperatureCommand = _protocol.FormatGetTemperature();
            // find the reply of temperatureCommand
            var temperatureReply = await ExchangeUnlockedAsync(temperatureCommand, cancellationToken);
            if (temperatureReply is not ResponseMessage temperatureResponse
                || !_protocol.TryGetTemperatureCelsius(temperatureResponse, out var temperature))
            {
                throw ToReadingFailure("temperature", "C", temperatureCommand, temperatureReply);
            }

            var pressureCommand = _protocol.FormatGetPressure();
            var pressureReply = await ExchangeUnlockedAsync(pressureCommand, cancellationToken);
            if (pressureReply is not ResponseMessage pressureResponse
                || !_protocol.TryGetPressureMbar(pressureResponse, out var pressure))
            {
                throw ToReadingFailure("pressure", "mbar", pressureCommand, pressureReply);
            }

            return (temperature, pressure);
        }
        finally
        {
            _exchangeLock.Release();
        }
    }

    /// <summary>
    /// Stops listening to the device. The device itself is owned by whoever created it.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    public void Dispose()
    {
        _device.LineReceived -= OnLineReceived;
        _device.ConnectionLost -= OnConnectionLost;
        _exchangeLock.Dispose();
    }

    /// <summary>
    /// Refuses a command that changes the device while the device does not answer.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>
    /// DeviceException when the device stopped answering.
    /// </Exceptions>
    private void EnsureDeviceAnswering()
    {
        if (!Status.DeviceAnswering)
        {
            throw new DeviceException("The device is not answering. Please wait until it is connected again.");
        }
    }

    /// <summary>
    /// Checks that a connection exists before a command is sent.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>
    /// DeviceNotConnectedException when the state is not Connected or Connecting.
    /// </Exceptions>
    /// <remarks>
    /// Connecting counts as connected, because ConnectAsync reads the mode while the state is still Connecting.
    /// </remarks>
    private void EnsureConnected()
    {
        if (Status.State != ConnectionState.Connected && Status.State != ConnectionState.Connecting)
        {
            throw new DeviceNotConnectedException();
        }
    }

    /// <summary>
    /// Asks the device for its mode and reads the answer.
    /// </summary>
    /// <returns>The mode the device reports.</returns>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <Exceptions>
    /// DeviceNotConnectedException, DeviceTimeoutException, DeviceRejectedException or DeviceProtocolException.
    /// </Exceptions>
    /// <remarks>
    /// The caller holds the exchange lock.
    /// </remarks>
    private async Task<DeviceMode> ReadModeUnlockedAsync(CancellationToken cancellationToken)
    {
        var command = _protocol.FormatGetMode();
        var reply = await ExchangeUnlockedAsync(command, cancellationToken);
        if (reply is ResponseMessage response && _protocol.TryGetMode(response, out var mode))
        {
            return mode;
        }

        throw ToFailure(command, reply);
    }

    /// <summary>
    /// Reads the device's mode and, when it is still in Simulation mode, switches it to Runtime.
    /// </summary>
    /// <returns>The mode after the exchange: Runtime, or whatever else the device reported.</returns>
    /// <param name="cancellationToken">Cancels the commands.</param>
    /// <Exceptions>
    /// DeviceNotConnectedException, DeviceTimeoutException, DeviceRejectedException or DeviceProtocolException.
    /// </Exceptions>
    /// <remarks>
    /// The caller holds the exchange lock. Used after a connect and when a silent device answers again
    /// (Runtime is the mode after every connect).
    /// </remarks>
    private async Task<DeviceMode> ReadModeAndEnsureRuntimeUnlockedAsync(CancellationToken cancellationToken)
    {
        var mode = await ReadModeUnlockedAsync(cancellationToken);
        if (mode == DeviceMode.Simulation)
        {
            await ExpectAckUnlockedAsync(_protocol.FormatSetMode(DeviceMode.Runtime), cancellationToken);
            mode = DeviceMode.Runtime;
        }

        return mode;
    }

    /// <summary>
    /// Sends a set command and checks that the device accepted it with ACK 0.
    /// </summary>
    /// <returns>A task that finishes when the device accepted the command.</returns>
    /// <param name="command">The command line to send.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <Exceptions>
    /// DeviceRejectedException when the ACK code is not 0. DeviceNotConnectedException, DeviceTimeoutException or
    /// DeviceProtocolException when the exchange fails or the reply is not an ACK.
    /// </Exceptions>
    /// <remarks>
    /// The caller holds the exchange lock.
    /// </remarks>
    private async Task ExpectAckUnlockedAsync(string command, CancellationToken cancellationToken)
    {
        var reply = await ExchangeUnlockedAsync(command, cancellationToken);
        if (reply is AckMessage ack)
        {
            if (!ack.IsSuccess)
            {
                _logger.Warning("The device refused '{Command}' with status {Status}.", command, ack.StatusCode);
                throw new DeviceRejectedException(ack.StatusCode);
            }

            return;
        }

        throw ToFailure(command, reply);
    }

    /// <summary>
    /// Turns a reading reply that could not be used into an exception, naming the unit when that was the problem.
    /// </summary>
    /// <returns>
    /// A DeviceUnitException when the reply is a number in another unit; otherwise what ToFailure returns. The caller throws it.
    /// </returns>
    /// <param name="quantity">What was read: "temperature" or "pressure".</param>
    /// <param name="expectedUnit">The unit the software asked for, for the message.</param>
    /// <param name="command">The command that was sent.</param>
    /// <param name="reply">The reply that was received.</param>
    /// <Exceptions>
    /// None. The exception is returned, not thrown.
    /// </Exceptions>
    /// <remarks>
    /// A reply in the wrong unit is logged as a warning with the unit it carried.
    /// </remarks>
    private DeviceException ToReadingFailure(string quantity, string expectedUnit, string command, DeviceMessage reply)
    {
        if (reply is ResponseMessage response && _protocol.TryGetReadingUnit(response, out var unit))
        {
            _logger.Warning(
                "The device sent the {Quantity} in '{Unit}' for '{Command}' (reply '{Reply}'); only {Expected} is accepted.",
                quantity, unit, command, reply.RawLine.Trim(), expectedUnit);
            return new DeviceUnitException(quantity, unit, expectedUnit, command, reply.RawLine);
        }

        return ToFailure(command, reply);
    }

    /// <summary>
    /// Turns a reply that is not the expected kind into an exception: a refusal if it is an ACK, otherwise not understood.
    /// </summary>
    /// <returns>A DeviceRejectedException for an ACK reply, a DeviceProtocolException for any other reply. The caller throws it.</returns>
    /// <param name="command">The command that was sent.</param>
    /// <param name="reply">The reply that was received.</param>
    /// <Exceptions>
    /// None. The exception is returned, not thrown.
    /// </Exceptions>
    /// <remarks>
    /// A reply that is not understood is also logged as a warning.
    /// </remarks>
    private DeviceException ToFailure(string command, DeviceMessage reply)
    {
        if (reply is AckMessage ack)
        {
            return new DeviceRejectedException(ack.StatusCode);
        }

        _logger.Warning("The reply '{Reply}' to '{Command}' was not understood.", reply.RawLine.Trim(), command);
        return new DeviceProtocolException(command, reply.RawLine);
    }

    /// <summary>
    /// Sends one command and waits for the next ACK or RSP line, which is its reply.
    /// </summary>
    /// <returns>The reply message.</returns>
    /// <param name="command">The command line to send.</param>
    /// <param name="cancellationToken">Cancels the exchange.</param>
    /// <Exceptions>
    /// DeviceNotConnectedException when the device is not connected. DeviceTimeoutException when no reply comes within
    /// the reply timeout. DeviceException when the connection is lost while waiting. OperationCanceledException when
    /// the caller cancels.
    /// </Exceptions>
    /// <remarks>
    /// The caller holds the exchange lock, so only one command is in flight. The
    /// polls are logged at Debug level and every other command at Information
    /// level (FR-LOG-03). OnLineReceived completes the waiting reply.
    /// </remarks>
    private async Task<DeviceMessage> ExchangeUnlockedAsync(string command, CancellationToken cancellationToken)
    {
        if (!_device.IsConnected)
        {
            throw new DeviceNotConnectedException();
        }

        var pending = new TaskCompletionSource<DeviceMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_stateLock)
        {
            _pending = pending;
        }

        try
        {
            // The polls (temperature and pressure) repeat every second, so they are logged at Debug;
            // every other command (mode, manual values) is logged at Information (FR-LOG-03).
            var trafficLevel = IsPoll(command) ? LogEventLevel.Debug : LogEventLevel.Information;
            _logger.Write(trafficLevel, "Command: {Command}", command);
            try
            {
                await _device.SendLineAsync(command, cancellationToken);
            }
            catch (InvalidOperationException)
            {
                throw new DeviceNotConnectedException();
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_replyTimeout);
            await using var registration = timeout.Token.Register(() => pending.TrySetCanceled());
            try
            {
                var reply = await pending.Task;
                _logger.Write(trafficLevel, "Reply: {Reply}", reply.RawLine.Trim());
                return reply;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.Warning("The device did not answer '{Command}' within {Timeout} ms.", command, (int)_replyTimeout.TotalMilliseconds);
                throw new DeviceTimeoutException(command);
            }
        }
        finally
        {
            lock (_stateLock)
            {
                _pending = null;
            }
        }
    }

    /// <summary>
    /// Tells whether a command is one of the two that the acquisition loop repeats every interval.
    /// </summary>
    /// <returns>True for a get temperature or get pressure command.</returns>
    /// <param name="command">The command line.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    private static bool IsPoll(string command)
    {
        return command.StartsWith("get temperature", StringComparison.OrdinalIgnoreCase)
            || command.StartsWith("get pressure", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Handles a line from the device: gives an ACK or RSP line to the command that is waiting, and logs the rest.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="line">The line as received, without the line ending.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    /// <remarks>
    /// Runs on the thread of the device. An ACK or RSP line with no command
    /// waiting is dropped with a warning. A NOTIFY line is only logged, because
    /// alarms are decided in the backend. A line that cannot be understood is dropped.
    /// </remarks>
    private void OnLineReceived(string line)
    {
        var message = _protocol.Parse(line);
        switch (message)
        {
            case AckMessage or ResponseMessage:
                TaskCompletionSource<DeviceMessage>? pending;
                lock (_stateLock)
                {
                    pending = _pending;
                }

                if (pending is null || !pending.TrySetResult(message))
                {
                    _logger.Warning("A reply arrived with no command waiting and was dropped: {Line}", line.Trim());
                }

                break;

            case NotificationMessage notification:
                _logger.Information("The device sent a notification: {Line}", notification.RawLine.Trim());
                break;

            default:
                _logger.Warning("A line that could not be understood was dropped: {Line}", line.Trim());
                break;
        }
    }

    /// <summary>
    /// Handles a lost connection: fails the waiting command, sets the Error status and starts the follow-up work.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="reason">Why the connection was lost, for the log.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    /// <remarks>
    /// Runs on the thread of the device. Publishing the status and raising
    /// Disconnected are started without waiting for them, so the device thread is not blocked.
    /// </remarks>
    private void OnConnectionLost(string reason)
    {
        TaskCompletionSource<DeviceMessage>? pending;
        string? port;
        lock (_stateLock)
        {
            pending = _pending;
            port = _status.PortName;
        }

        pending?.TrySetException(new DeviceException("The connection to the device was lost."));
        _logger.Warning("Connection lost: {Reason}", reason);
        SetStatus(ConnectionState.Error, DeviceMode.Unknown, port, "The connection to the device was lost. Please check the cable and connect again.");
        _ = PublishAndRaiseAfterLossAsync();
    }

    /// <summary>
    /// Tells the browsers about a lost connection and then raises the Disconnected event.
    /// </summary>
    /// <returns>A task that finishes when both steps are done.</returns>
    /// <Exceptions>
    /// None; a failure is logged, because nobody awaits this task.
    /// </Exceptions>
    private async Task PublishAndRaiseAfterLossAsync()
    {
        try
        {
            await PublishStatusAsync();
            await RaiseDisconnectedAsync();
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Handling the lost connection failed.");
        }
    }

    /// <summary>
    /// Calls the Disconnected handlers one after the other and waits for each.
    /// </summary>
    /// <returns>A task that finishes when every handler has finished.</returns>
    /// <Exceptions>
    /// None; a failing handler is logged and the next handler still runs.
    /// </Exceptions>
    private Task RaiseDisconnectedAsync() => RaiseAsync(Disconnected);

    /// <summary>
    /// Calls the handlers of an event one after the other and waits for each.
    /// </summary>
    /// <returns>A task that finishes when every handler has finished.</returns>
    /// <param name="handlers">The event's handlers; null when nobody listens.</param>
    /// <Exceptions>
    /// None; a failing handler is logged and the next handler still runs.
    /// </Exceptions>
    private async Task RaiseAsync(Func<Task>? handlers)
    {
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList().Cast<Func<Task>>())
        {
            try
            {
                await handler();
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "A disconnect handler failed.");
            }
        }
    }

    /// <summary>
    /// Replaces the connection status.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="state">The new connection state.</param>
    /// <param name="mode">The device mode; Unknown when not known.</param>
    /// <param name="port">The port name; an empty or blank name is stored as null.</param>
    /// <param name="message">A friendly message for the user, for example after an error; null when there is none.</param>
    /// <param name="deviceAnswering">False while the port is open but the device does not answer.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    /// <remarks>
    /// Takes the state lock. Any mode other than Simulation also clears the held simulation values.
    /// The status is not published here; the caller does that.
    /// </remarks>
    private void SetStatus(ConnectionState state, DeviceMode mode, string? port, string? message, bool deviceAnswering = true)
    {
        lock (_stateLock)
        {
            _status = new ConnectionStatus(state, mode, string.IsNullOrWhiteSpace(port) ? null : port, message, deviceAnswering);
            if (mode != DeviceMode.Simulation)
            {
                _heldSimulation = null;
            }
        }
    }

    /// <summary>
    /// Sends the current connection status to the browsers.
    /// </summary>
    /// <returns>A task that finishes when the notifier has sent it.</returns>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    private Task PublishStatusAsync() => _notifier.ConnectionStateAsync(Status);
}
