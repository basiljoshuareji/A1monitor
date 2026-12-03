using A1.Monitor.Core.Errors;
using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;
using Serilog;

namespace A1.Monitor.Infrastructure.Services;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Holds the current user settings in memory and keeps settings.json in step.
/// </summary>
/// <remarks>
/// Loads the file once at creation (defaults and a warning when it is missing
/// or corrupt). Every change is checked again here, in the backend, before it
/// is saved (NFR-REL-03): an invalid change throws RequestValidationException
/// and nothing is written. Thresholds, the acquisition rate and the display
/// settings live here only and are never sent to the device (decision of
/// 02-Dec-2026). Callers always get a copy, so nobody can change the live
/// settings by accident. The Changed event is raised after a successful change.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class SettingsService
{
    private readonly ISettingsStore _store;
    private readonly ILogger _logger;
    private readonly object _lock = new();
    private AppSettings _current;

    /// <summary>
    /// Loads the settings.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="store">The settings store (the JSON file).</param>
    /// <param name="logger">The Serilog logger.</param>
    /// <Exceptions>
    /// ArgumentNullException when an argument is null.
    /// </Exceptions>
    public SettingsService(ISettingsStore store, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(logger);

        _store = store;
        _logger = logger.ForContext<SettingsService>();

        var loaded = store.Load();
        _current = loaded.Settings;
        LoadWarning = loaded.Warning;
    }

    /// <summary>A warning for the user when the settings file was missing or corrupt; otherwise null.</summary>
    public string? LoadWarning { get; }

    /// <summary>Raised after a successful change, with a copy of the new settings.</summary>
    public event Action<AppSettings>? Changed;

    /// <summary>A copy of the current settings.</summary>
    public AppSettings Current
    {
        get
        {
            lock (_lock)
            {
                return _current.Clone();
            }
        }
    }

    /// <summary>
    /// Changes the thresholds of both quantities (FR-THR-01, FR-THR-02).
    /// </summary>
    /// <returns>A copy of the new settings.</returns>
    /// <param name="temperature">The temperature limits in degrees Celsius.</param>
    /// <param name="pressure">The pressure limits in mbar.</param>
    /// <Exceptions>
    /// RequestValidationException when a limit is not valid. IOException when the file cannot be written.
    /// </Exceptions>
    public AppSettings UpdateThresholds(ThresholdSettings temperature, ThresholdSettings pressure)
    {
        ArgumentNullException.ThrowIfNull(temperature);
        ArgumentNullException.ThrowIfNull(pressure);

        var changed = Change(s =>
        {
            s.Temperature = new ThresholdSettings { Low = temperature.Low, High = temperature.High };
            s.Pressure = new ThresholdSettings { Low = pressure.Low, High = pressure.High };
        });
        _logger.Information(
            "Thresholds changed: temperature {TemperatureLow} to {TemperatureHigh} C, pressure {PressureLow} to {PressureHigh} mbar.",
            temperature.Low, temperature.High, pressure.Low, pressure.High);
        return changed;
    }

    /// <summary>
    /// Changes the acquisition (polling) rate (FR-ACQ-03).
    /// </summary>
    /// <returns>A copy of the new settings.</returns>
    /// <param name="seconds">The interval in seconds, 1 to 5.</param>
    /// <Exceptions>
    /// RequestValidationException when the rate is not allowed. IOException when the file cannot be written.
    /// </Exceptions>
    public AppSettings UpdateRate(int seconds)
    {
        var changed = Change(s => s.AcquisitionRateSeconds = seconds);
        _logger.Information("The acquisition rate was changed to {Seconds} s.", seconds);
        return changed;
    }

    /// <summary>
    /// Changes the window of one or both live graphs (FR-GRF-05). A graph whose value is null keeps its window.
    /// </summary>
    /// <returns>A copy of the new settings.</returns>
    /// <param name="temperatureMinutes">The window of the temperature graph (30, 60 or 180), or null to keep it.</param>
    /// <param name="pressureMinutes">The window of the pressure graph (30, 60 or 180), or null to keep it.</param>
    /// <Exceptions>
    /// RequestValidationException when no window is given or a window is not one of the options. IOException when the file cannot be written.
    /// </Exceptions>
    public AppSettings UpdateGraphWindow(int? temperatureMinutes, int? pressureMinutes)
    {
        if (temperatureMinutes is null && pressureMinutes is null)
        {
            throw new RequestValidationException("Please give the window of at least one graph.");
        }

        var changed = Change(s =>
        {
            s.Display.TemperatureWindowMinutes = temperatureMinutes ?? s.Display.TemperatureWindowMinutes;
            s.Display.PressureWindowMinutes = pressureMinutes ?? s.Display.PressureWindowMinutes;
        });
        _logger.Information(
            "The graph windows are now {Temperature} minutes (temperature) and {Pressure} minutes (pressure).",
            changed.Display.TemperatureWindowMinutes,
            changed.Display.PressureWindowMinutes);
        return changed;
    }

    /// <summary>
    /// Remembers the serial port parameters for the next start (FR-CONN-06).
    /// </summary>
    /// <returns>A copy of the new settings.</returns>
    /// <param name="connection">The parameters.</param>
    /// <Exceptions>
    /// RequestValidationException when a parameter is not valid. IOException when the file cannot be written.
    /// </Exceptions>
    public AppSettings UpdateConnection(ConnectionSettings connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        return Change(s => s.Connection = new ConnectionSettings
        {
            PortName = connection.PortName,
            BaudRate = connection.BaudRate,
            DataBits = connection.DataBits,
            Parity = connection.Parity,
            StopBits = connection.StopBits,
        });
    }

    /// <summary>
    /// Remembers the device's mode in the file (the device's real mode wins on connect).
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="mode">The mode that the device reported.</param>
    /// <Exceptions>
    /// IOException when the file cannot be written.
    /// </Exceptions>
    public void RememberMode(DeviceMode mode)
    {
        if (mode == DeviceMode.Unknown)
        {
            return;
        }

        Change(s => s.Mode = mode, raise: false);
    }

    /// <summary>
    /// Restores the built-in defaults for the limits, the reading rate and the graph windows, keeps the
    /// port settings and the stored mode, and writes the result to the file (FR-CFG-03).
    /// </summary>
    /// <returns>A copy of the new settings.</returns>
    /// <Exceptions>
    /// IOException when the file cannot be written; the current settings stay as they were.
    /// </Exceptions>
    /// <remarks>
    /// The port settings are the user's choice of hardware, not a preference, so a reset leaves
    /// them as they are. The stored mode records the mode that the device reported last, and a
    /// reset sends nothing to the device, so it is kept too; otherwise the file could say Runtime
    /// while the device is still in Simulation. The save and the swap happen under the same lock
    /// as every other change.
    /// </remarks>
    public AppSettings Reset()
    {
        AppSettings snapshot;
        lock (_lock)
        {
            var defaults = AppSettings.Default();
            var kept = _current.Clone();
            defaults.Connection = kept.Connection;
            defaults.Mode = kept.Mode;
            _store.Save(defaults);
            _current = defaults;
            snapshot = _current.Clone();
        }

        _logger.Information("Settings were reset to the defaults; the port settings and the stored mode were kept.");
        Changed?.Invoke(snapshot);
        return snapshot;
    }

    /// <summary>
    /// Applies an edit to a copy of the settings, checks it, saves it to the file and makes it the current settings.
    /// </summary>
    /// <returns>A copy of the new settings.</returns>
    /// <param name="edit">The change to make on the copy.</param>
    /// <param name="raise">True to raise the Changed event after the save; false to stay silent.</param>
    /// <Exceptions>
    /// RequestValidationException when the changed settings are not valid; nothing is saved then. IOException when
    /// the file cannot be written; the current settings stay as they were.
    /// </Exceptions>
    /// <remarks>
    /// The check, the save and the swap happen under one lock, so two changes cannot mix. The Changed event is
    /// raised after the lock is released.
    /// </remarks>
    private AppSettings Change(Action<AppSettings> edit, bool raise = true)
    {
        AppSettings snapshot;
        lock (_lock)
        {
            var candidate = _current.Clone();
            edit(candidate);

            var check = SettingsValidator.Validate(candidate);
            if (!check.IsValid)
            {
                throw new RequestValidationException(check.Errors);
            }

            _store.Save(candidate);
            _current = candidate;
            snapshot = candidate.Clone();
        }

        if (raise)
        {
            Changed?.Invoke(snapshot);
        }

        return snapshot;
    }
}
