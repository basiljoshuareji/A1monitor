using A1.Monitor.Core.Alarms;
using A1.Monitor.Core.Data;
using A1.Monitor.Core.Device;
using A1.Monitor.Core.Live;
using A1.Monitor.Core.Samples;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace A1.Monitor.Infrastructure.Services;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The single acquisition loop: poll the device, build a sample, check the
/// alarms, push to the UI and save to the database.
/// </summary>
/// <remarks>
/// One loop, no queue and no buffer (CLAUDE.md). Once per acquisition interval
/// (1 to 5 s, read fresh every cycle so a change takes effect at once) it asks
/// the device for temperature and pressure, builds the Sample, lets the
/// AlarmEngine compare it with the user's thresholds, pushes the sample and
/// alarm changes to the UI, then saves them. Order and failure rules:
/// alarm rows are saved first (they are rare), the sample is pushed to the UI
/// before it is saved, and every database call is wrapped in try/catch with a
/// short timeout (FR-DAT-05): when the database is down the live view and the
/// alarms carry on, the user gets one warning, and saving is retried every
/// few seconds. A bad or missing reading is logged, counted and skipped
/// (FR-ACQ-05); after several in a row the user is told once. When the
/// connection closes, open alarms are closed. No exception ends the loop.
/// While the user's manual Simulation values are held (FR-SIM-01), the live
/// view and the alarms use those values, and the saved row keeps the values
/// the device reported.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class AcquisitionService : BackgroundService
{
    private readonly DeviceSessionService _session;
    private readonly SettingsService _settings;
    private readonly AlarmEngine _alarmEngine;
    private readonly ISampleRepository _samples;
    private readonly IAlarmRepository _alarms;
    private readonly ILiveNotifier _notifier;
    private readonly LiveState _liveState;
    private readonly ILogger _logger;
    private readonly TimeProvider _time;
    private readonly AcquisitionOptions _options;

    private int _consecutiveFailures;
    private bool _databaseAvailable = true;
    private DateTimeOffset _nextDatabaseAttempt = DateTimeOffset.MinValue;

    /// <summary>
    /// Creates the service. It starts polling when the host starts it.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="session">The device session.</param>
    /// <param name="settings">The settings service (thresholds and rate).</param>
    /// <param name="alarmEngine">The alarm engine; one instance for the whole run.</param>
    /// <param name="samples">Where samples are saved.</param>
    /// <param name="alarms">Where alarms are saved.</param>
    /// <param name="notifier">Sends live events to the UI.</param>
    /// <param name="liveState">The state that pages read when they load.</param>
    /// <param name="logger">The Serilog logger.</param>
    /// <param name="timeProvider">The clock; null uses the system clock.</param>
    /// <param name="options">Timing options; null uses the defaults.</param>
    /// <Exceptions>
    /// ArgumentNullException when a required argument is null.
    /// </Exceptions>
    public AcquisitionService(
        DeviceSessionService session,
        SettingsService settings,
        AlarmEngine alarmEngine,
        ISampleRepository samples,
        IAlarmRepository alarms,
        ILiveNotifier notifier,
        LiveState liveState,
        ILogger logger,
        TimeProvider? timeProvider = null,
        AcquisitionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(alarmEngine);
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(alarms);
        ArgumentNullException.ThrowIfNull(notifier);
        ArgumentNullException.ThrowIfNull(liveState);
        ArgumentNullException.ThrowIfNull(logger);

        _session = session;
        _settings = settings;
        _alarmEngine = alarmEngine;
        _samples = samples;
        _alarms = alarms;
        _notifier = notifier;
        _liveState = liveState;
        _logger = logger.ForContext<AcquisitionService>();
        _time = timeProvider ?? TimeProvider.System;
        _options = options ?? new AcquisitionOptions();

        _session.Disconnected += HandleDisconnectedAsync;
        _session.DeviceStoppedAnswering += HandleDisconnectedAsync;
    }

    /// <summary>
    /// Does one polling cycle: read, build, check alarms, push, save.
    /// </summary>
    /// <returns>True when a sample was produced; false when the device is not connected.</returns>
    /// <param name="cancellationToken">Cancels the cycle.</param>
    /// <Exceptions>
    /// DeviceException when a reading fails (the loop catches it). Database and notifier errors are handled inside.
    /// </Exceptions>
    public async Task<bool> PollOnceAsync(CancellationToken cancellationToken = default)
    {
        if (_session.Status.State != ConnectionState.Connected)
        {
            return false;
        }

        if (!_session.Status.DeviceAnswering)
        {
            // The device stopped answering earlier. One quick probe per cycle (get mode); when it answers, the
            // connection is taken up again and this cycle reads the values as usual.
            if (!await _session.TryRestoreDeviceAsync(cancellationToken))
            {
                return false;
            }

            _consecutiveFailures = 0;
        }

        var (temperature, pressure) = await _session.ReadValuesAsync(cancellationToken);
        var now = _time.GetUtcNow().UtcDateTime;
        var settings = _settings.Current;
        var mode = _session.Status.Mode;

        // The row that is saved always holds what the device reported. While the user's manual values are held
        // (Simulation mode), the live view and the alarms use those values instead (FR-SIM-01).
        var sample = SampleBuilder.Build(now, temperature, pressure, mode, settings);
        var held = _session.HeldSimulation;
        var live = sample;
        var shownTemperature = temperature;
        var shownPressure = pressure;
        if (held is not null)
        {
            shownTemperature = held.Temperature;
            shownPressure = held.Pressure;
            live = SampleBuilder.Build(now, shownTemperature, shownPressure, mode, settings);
        }

        // The flag marks the time when the manual values were in use, for the Simulation start and end lines on the graphs.
        sample.ManualValues = held is not null;
        live.ManualValues = held is not null;

        // check if the sample is in range or not
        var changes = _alarmEngine.Evaluate(now, shownTemperature, shownPressure, settings.TemperatureRange(), settings.PressureRange());
        _liveState.Update(live, _alarmEngine.ActiveAlarms);

        // Records alarm events in the database: a new row when an alarm starts, and the end time when it ends.
        foreach (var change in changes)
        {
            await SaveAsync(token => _alarms.SaveAsync(change.Alarm, token), "alarm");
        }

        // Calls SignalRLiveNotifier.SampleAsync, which broadcasts the sample to the browsers.
        await _notifier.SampleAsync(live);
        foreach (var change in changes)
        {
            _logger.Information(
                "Alarm {Kind}: {Quantity} {Type}, value {Value}, limit {Limit}.",
                change.Kind,
                change.Alarm.Quantity,
                change.Alarm.Type,
                change.Alarm.Value,
                change.Alarm.Limit);
            // Calls SignalRLiveNotifier.AlarmAsync, which broadcasts the alarm to the browsers.
            await _notifier.AlarmAsync(change);
        }

        // Writes the sample to the database.
        // _samples is a object of ISampleRepository
        await SaveAsync(token => _samples.AddAsync(sample, token), "sample");

        _consecutiveFailures = 0;
        return true;
    }

    /// <summary>
    /// Closes the open alarms and clears the live state after a disconnect.
    /// </summary>
    /// <returns>A task that finishes when the alarm rows are saved and the UI is told.</returns>
    /// <Exceptions>
    /// None; failures are logged.
    /// </Exceptions>
    public async Task HandleDisconnectedAsync()
    {
        var changes = _alarmEngine.CloseAll(_time.GetUtcNow().UtcDateTime);
        foreach (var change in changes)
        {
            await SaveAsync(token => _alarms.SaveAsync(change.Alarm, token), "alarm");
            await _notifier.AlarmAsync(change);
        }

        _liveState.Clear();
        _consecutiveFailures = 0;
    }

    /// <summary>
    /// Stops the loop and then closes the port, so it is released on shutdown.
    /// </summary>
    /// <returns>A task that finishes when the port is released.</returns>
    /// <param name="cancellationToken">Cancels the stop.</param>
    /// <Exceptions>
    /// None; failures are logged.
    /// </Exceptions>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        try
        {
            await _session.DisconnectAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Closing the connection at shutdown failed.");
        }
    }

    /// <summary>
    /// for the rate to stay steady even though a poll takes 0.2 s. 
    /// </summary>
    /// <returns>A task that finishes when the loop ends.</returns>
    /// <param name="stoppingToken">Signals that the application is stopping.</param>
    /// <Exceptions>
    /// None; every exception in a cycle is caught and logged (NFR-REL-01).
    /// </Exceptions>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.Information("The acquisition loop started.");
        while (!stoppingToken.IsCancellationRequested)
        {
            var started = _time.GetTimestamp();
            await RunCycleAsync(stoppingToken);

            var interval = TimeSpan.FromSeconds(_settings.Current.AcquisitionRateSeconds);
            var remaining = interval - _time.GetElapsedTime(started);
            if (remaining > TimeSpan.Zero)
            {
                try
                {
                    await Task.Delay(remaining, _time, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        _logger.Information("The acquisition loop stopped.");
    }

    /// <summary>
    /// Does one polling cycle with all the failure handling of the loop.
    /// </summary>
    /// <returns>A task that finishes when the cycle is done; it never throws for a device or database problem.</returns>
    /// <param name="stoppingToken">Signals that the application is stopping.</param>
    /// <Exceptions>
    /// None; every exception is caught and logged (NFR-REL-01).
    /// </Exceptions>
    /// <remarks>
    /// Public so tests can run one cycle without waiting for the loop's timer.
    /// </remarks>
    public async Task RunCycleAsync(CancellationToken stoppingToken)
    {
        try
        {
            await PollOnceAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The application is stopping.
        }
        catch (DeviceNotConnectedException)
        {
            // The connection closed between the check and the read; nothing to report.
        }
        catch (DeviceTimeoutException ex)
        {
            _consecutiveFailures++;
            _logger.Warning("A reading was skipped ({Count} in a row): {Message}", _consecutiveFailures, ex.Message);
            if (_consecutiveFailures >= _options.FailuresBeforeNoAnswer)
            {
                // The device was closed on its side (the port stays open here, so nothing tells us). The connection is
                // kept, but the status says that the device does not answer; the loop then probes until it is back.
                await _session.MarkDeviceSilentAsync();
            }
        }
        catch (DeviceException ex)
        {
            // The device answered, but with a refusal or a line that is not understood: it is alive, so this does not
            // count towards "not answering" and it does not drop the held simulation values.
            _consecutiveFailures = 0;
            _logger.Warning("A reading was skipped: {Message}", ex.Message);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "An unexpected error stopped one acquisition cycle; the loop continues.");
        }
    }

    /// <summary>
    /// Runs a database save with a short timeout. On failure, skip the save, retry every second (FR-DAT-05).
    /// </summary>
    /// <returns>A task that finishes when the save is done, failed or skipped.</returns>
    /// <param name="save">The save to run; it receives a token that is cancelled after the database timeout.</param>
    /// <param name="what">The name of the data, such as "sample", used in the log message.</param>
    /// <Exceptions>
    /// None; every failure is caught and logged.
    /// </Exceptions>
    /// <remarks>
    /// While the database is marked unavailable, the save is skipped until the
    /// retry time has passed. The first failure sets the state and sends one
    /// notice; the first success after that sends a notice that the database is back.
    /// </remarks>
    private async Task SaveAsync(Func<CancellationToken, Task> save, string what)
    {
        var now = _time.GetUtcNow();
        if (!_databaseAvailable && now < _nextDatabaseAttempt)
        {
            return;
        }

        using var timeout = new CancellationTokenSource(_options.DatabaseTimeout);
        try
        {
            await save(timeout.Token);
        }
        catch (Exception ex)
        {
            _nextDatabaseAttempt = now + _options.DatabaseRetryInterval;
            if (_databaseAvailable)
            {
                _databaseAvailable = false;
                _liveState.SetDatabaseAvailable(false);
                _logger.Warning(ex, "The database is not available; the {What} was not saved. Live monitoring continues.", what);
                await SafeNoticeAsync(NoticeLevel.Warning, "The database is not available. Live monitoring continues, but readings are not saved.");
            }

            return;
        }

        if (!_databaseAvailable)
        {
            _databaseAvailable = true;
            _liveState.SetDatabaseAvailable(true);
            _logger.Information("The database is available again.");
            await SafeNoticeAsync(NoticeLevel.Info, "The database is available again. Readings are being saved.");
        }
    }

    /// <summary>
    /// Sends a notice to the browsers and ignores a failure to send it.
    /// </summary>
    /// <returns>A task that finishes when the notice is sent or has failed.</returns>
    /// <param name="level">How serious the notice is.</param>
    /// <param name="message">The friendly text shown to the user.</param>
    /// <Exceptions>
    /// None; a failure is logged as a warning.
    /// </Exceptions>
    private async Task SafeNoticeAsync(NoticeLevel level, string message)
    {
        try
        {
            await _notifier.ErrorAsync(level, message);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Sending a notice failed.");
        }
    }
}
