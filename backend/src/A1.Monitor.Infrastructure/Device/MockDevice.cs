using System.Globalization;
using A1.Monitor.Core.Conversion;
using A1.Monitor.Core.Device;
using A1.Monitor.Core.Settings;
using Serilog;

namespace A1.Monitor.Infrastructure.Device;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// An in-memory stand-in for the device. It answers the firmware CLI the
/// way the real simulator does (checked on 02-Dec-2026), so the rest of the
/// software cannot tell it from the simulator.
/// </summary>
/// <remarks>
/// Used for development, demos and tests. Behaviour copied from the
/// simulator: replies RSP RUNTIME or RSP SIMULATION (not ...MODE); pressure
/// is shown in hPa by default, MBAR when the command names mbar; an unknown
/// get gives RSP ERROR and an unknown command gives ACK 2; the commands "set
/// temperatureThreshold" and "set pressureThreshold" are refused with ACK 2
/// and the matching get commands return the current value; the alarm flags
/// follow a fixed window (temperature 20 to 30 C, pressure 400 to 900 hPa);
/// no NOTIFY lines are sent. Runtime mode produces a smooth temperature
/// (20 to 30 C, 60 s period) and pressure (400 to 900 hPa, 90 s period) from
/// the clock; Simulation mode holds the values set by the software. One
/// deliberate difference: the mock refuses a bad unit with ACK 1, where the
/// simulator accepts it. Commands are case-sensitive, units and on/off are
/// not. Calibration commands get ACK 2 (out of scope). The reply is raised
/// through LineReceived before SendLineAsync returns.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class MockDevice : ISerialDevice
{
    private const double TemperatureMean = 25.0;
    private const double TemperatureAmplitude = 5.0;
    private const double TemperaturePeriodSeconds = 60.0;
    private const double PressureMean = 650.0;
    private const double PressureAmplitude = 250.0;
    private const double PressurePeriodSeconds = 90.0;

    // The window the simulator raises its own alarm flags against.
    private const double DeviceTemperatureLow = 20.0;
    private const double DeviceTemperatureHigh = 30.0;
    private const double DevicePressureLow = 400.0;
    private const double DevicePressureHigh = 900.0;

    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly DateTimeOffset _startedAt;
    private readonly object _lock = new();

    private bool _connected;
    private bool _simulationMode;
    private bool _temperatureInCelsius = true;
    private bool _pressureInMbar = true;
    private double _simulatedTemperature = 25.0;
    private double _simulatedPressure = 650.0;

    /// <summary>
    /// Creates a mock device that starts in Runtime mode.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="logger">The Serilog logger.</param>
    /// <param name="timeProvider">The clock; null uses the system clock. Tests pass a manual clock.</param>
    /// <Exceptions>
    /// ArgumentNullException when the logger is null.
    /// </Exceptions>
    public MockDevice(ILogger logger, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(logger);

        _logger = logger.ForContext<MockDevice>();
        _time = timeProvider ?? TimeProvider.System;
        _startedAt = _time.GetUtcNow();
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
            lock (_lock)
            {
                return _connected;
            }
        }
    }

    /// <inheritdoc />
    public Task ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_lock)
        {
            if (_connected)
            {
                throw new InvalidOperationException("The mock device is already connected.");
            }

            _connected = true;
        }

        _logger.Information("Mock device connected (the port settings are ignored).");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DisconnectAsync()
    {
        lock (_lock)
        {
            _connected = false;
        }

        _logger.Information("Mock device disconnected.");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task SendLineAsync(string line, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(line);
        cancellationToken.ThrowIfCancellationRequested();

        string reply;
        lock (_lock)
        {
            if (!_connected)
            {
                throw new InvalidOperationException("The mock device is not connected.");
            }

            _logger.Debug("Mock device received: {Line}", line);
            reply = HandleCommand(line);
        }

        _logger.Debug("Mock device sends: {Line}", reply);
        LineReceived?.Invoke(reply);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Pretends that the cable was pulled, for tests of the lost-port path.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="reason">The text given to the ConnectionLost handlers.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    public void SimulateConnectionLoss(string reason)
    {
        lock (_lock)
        {
            _connected = false;
        }

        _logger.Warning("Mock device connection lost: {Reason}", reason);
        ConnectionLost?.Invoke(reason);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            _connected = false;
        }
    }

    // The caller holds the lock. Returns the one reply line for a command.
    private string HandleCommand(string line)
    {
        var tokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            return "ACK 2";
        }

        if (tokens[0] == "get")
        {
            return tokens.Length < 2 ? "RSP ERROR" : HandleGet(tokens[1], tokens[2..]);
        }

        if (tokens[0] == "set" && tokens.Length >= 2)
        {
            return "ACK " + HandleSet(tokens[1], tokens[2..]);
        }

        return "ACK 2";
    }

    private int HandleSet(string name, string[] args)
    {
        switch (name)
        {
            case "runtimeMode":
            case "simulationMode":
                if (args.Length != 0)
                {
                    return 1;
                }

                _simulationMode = name == "simulationMode";
                return 0;

            case "temperature":
                return SetSimulatedValue(args, isTemperature: true);

            case "pressure":
                return SetSimulatedValue(args, isTemperature: false);

            case "temperatureUnit":
                if (args.Length != 1 || !TryParseTemperatureUnit(args[0], out var celsius))
                {
                    return 1;
                }

                _temperatureInCelsius = celsius;
                return 0;

            case "pressureUnit":
                if (args.Length != 1 || !TryParsePressureUnit(args[0], out var mbar))
                {
                    return 1;
                }

                _pressureInMbar = mbar;
                return 0;

            case "buzzer":
                return args.Length == 1
                    && (args[0].Equals("on", StringComparison.OrdinalIgnoreCase) || args[0].Equals("off", StringComparison.OrdinalIgnoreCase))
                    ? 0
                    : 1;

            default:
                // Includes the threshold commands (the simulator refuses them) and the
                // calibration commands (out of scope).
                return 2;
        }
    }

    private int SetSimulatedValue(string[] args, bool isTemperature)
    {
        if (!_simulationMode)
        {
            return 3;
        }

        if (!TryReadValue(args, isTemperature, out var value))
        {
            return 1;
        }

        if (isTemperature)
        {
            _simulatedTemperature = value;
        }
        else
        {
            _simulatedPressure = value;
        }

        return 0;
    }

    private string HandleGet(string name, string[] args)
    {
        switch (name)
        {
            case "mode":
                return args.Length == 0 ? "RSP " + (_simulationMode ? "SIMULATION" : "RUNTIME") : "ACK 1";

            case "temperature":
            case "temperatureThreshold": // the simulator returns the current value here
                return FormatTemperatureAnswer(CurrentTemperature(), args);

            case "pressure":
            case "pressureThreshold": // the simulator returns the current value here
                return FormatPressureAnswer(CurrentPressure(), args);

            case "temperatureUnit":
                return args.Length == 0 ? "RSP " + (_temperatureInCelsius ? "C" : "F") : "ACK 1";

            case "pressureUnit":
                return args.Length == 0 ? "RSP " + (_pressureInMbar ? "hPa" : "PSI") : "ACK 1";

            case "alarmStatus":
                if (args.Length != 0)
                {
                    return "ACK 1";
                }

                var temperatureAlarm = IsOutside(CurrentTemperature(), DeviceTemperatureLow, DeviceTemperatureHigh);
                var pressureAlarm = IsOutside(CurrentPressure(), DevicePressureLow, DevicePressureHigh);
                return $"RSP TMP {(temperatureAlarm ? 1 : 0)} PRS {(pressureAlarm ? 1 : 0)} SYS_ERROR 0";

            default:
                return "RSP ERROR";
        }
    }

    private static bool IsOutside(double value, double low, double high) => value < low || value > high;

    private string FormatTemperatureAnswer(double celsius, string[] args)
    {
        var useCelsius = _temperatureInCelsius;
        if (args.Length > 1 || (args.Length == 1 && !TryParseTemperatureUnit(args[0], out useCelsius)))
        {
            return "ACK 1";
        }

        var value = useCelsius ? celsius : UnitConverter.CelsiusToFahrenheit(celsius);
        return string.Create(CultureInfo.InvariantCulture, $"RSP {value:F2} {(useCelsius ? "C" : "F")}");
    }

    // Default unit label is hPa; naming mbar in the command gives MBAR (as the simulator does).
    private string FormatPressureAnswer(double mbar, string[] args)
    {
        var useMbar = _pressureInMbar;
        var label = _pressureInMbar ? "hPa" : "PSI";
        if (args.Length > 1 || (args.Length == 1 && !TryParsePressureUnit(args[0], out useMbar)))
        {
            return "ACK 1";
        }

        if (args.Length == 1)
        {
            label = useMbar ? "MBAR" : "PSI";
        }

        var value = useMbar ? mbar : UnitConverter.MbarToPsi(mbar);
        return string.Create(CultureInfo.InvariantCulture, $"RSP {value:F2} {label}");
    }

    // Reads "<value> [unit]" and converts the value to Celsius or mbar.
    private bool TryReadValue(string[] args, bool isTemperature, out double value)
    {
        value = 0;
        if (args.Length is < 1 or > 2
            || !double.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            || !double.IsFinite(number))
        {
            return false;
        }

        if (isTemperature)
        {
            var celsius = _temperatureInCelsius;
            if (args.Length == 2 && !TryParseTemperatureUnit(args[1], out celsius))
            {
                return false;
            }

            value = celsius ? number : UnitConverter.FahrenheitToCelsius(number);
            return true;
        }

        var mbar = _pressureInMbar;
        if (args.Length == 2 && !TryParsePressureUnit(args[1], out mbar))
        {
            return false;
        }

        value = mbar ? number : UnitConverter.PsiToMbar(number);
        return true;
    }

    private static bool TryParseTemperatureUnit(string text, out bool celsius)
    {
        celsius = true;
        if (text.Equals("C", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (text.Equals("F", StringComparison.OrdinalIgnoreCase))
        {
            celsius = false;
            return true;
        }

        return false;
    }

    private static bool TryParsePressureUnit(string text, out bool mbar)
    {
        mbar = true;
        if (text.Equals("mbar", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (text.Equals("psi", StringComparison.OrdinalIgnoreCase))
        {
            mbar = false;
            return true;
        }

        return false;
    }

    private double CurrentTemperature()
    {
        return _simulationMode
            ? _simulatedTemperature
            : TemperatureMean + (TemperatureAmplitude * Math.Sin(2.0 * Math.PI * ElapsedSeconds() / TemperaturePeriodSeconds));
    }

    private double CurrentPressure()
    {
        return _simulationMode
            ? _simulatedPressure
            : PressureMean + (PressureAmplitude * Math.Sin(2.0 * Math.PI * ElapsedSeconds() / PressurePeriodSeconds));
    }

    private double ElapsedSeconds() => (_time.GetUtcNow() - _startedAt).TotalSeconds;
}
