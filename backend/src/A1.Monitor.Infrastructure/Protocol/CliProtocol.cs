using System.Globalization;
using A1.Monitor.Core.Conversion;
using A1.Monitor.Core.Device;
using A1.Monitor.Core.Models;

namespace A1.Monitor.Infrastructure.Protocol;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The real firmware CLI: builds "set" and "get" lines and parses the
/// device's ACK, RSP and NOTIFY lines.
/// </summary>
/// <remarks>
/// Source: "Head start project_A1_CLI Document" (received 02-Dec-2026).
/// Commands are built only from typed values, always with an explicit unit,
/// so the device's current unit setting does not matter. Numbers use the
/// invariant culture so a Windows regional setting cannot change a comma
/// into a decimal point. Keywords are matched without regard to case.
/// Calibration commands are deliberately not implemented (out of scope), and
/// neither are the threshold commands (thresholds are backend-only).
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class CliProtocol : IDeviceProtocol
{
    private const string NumberFormat = "0.######";

    /// <inheritdoc />
    public string FormatSetMode(DeviceMode mode)
    {
        return mode switch
        {
            DeviceMode.Runtime => "set runtimeMode",
            DeviceMode.Simulation => "set simulationMode",
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Only Runtime and Simulation can be set."),
        };
    }

    /// <inheritdoc />
    public string FormatGetMode() => "get mode";

    /// <inheritdoc />
    public string FormatGetTemperature() => "get temperature C";

    /// <inheritdoc />
    public string FormatGetPressure() => "get pressure mbar";

    /// <inheritdoc />
    public string FormatSetTemperature(double celsius) => $"set temperature {Number(celsius)} C";

    /// <inheritdoc />
    public string FormatSetPressure(double mbar) => $"set pressure {Number(mbar)} mbar";

    /// <inheritdoc />
    public string FormatSetTemperatureUnit(TemperatureUnit unit)
    {
        return unit switch
        {
            TemperatureUnit.Celsius => "set temperatureUnit C",
            TemperatureUnit.Fahrenheit => "set temperatureUnit F",
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unknown temperature unit."),
        };
    }

    /// <inheritdoc />
    public string FormatSetPressureUnit(PressureUnit unit)
    {
        return unit switch
        {
            PressureUnit.Mbar => "set pressureUnit mbar",
            PressureUnit.Psi => "set pressureUnit psi",
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unknown pressure unit."),
        };
    }

    /// <inheritdoc />
    public string FormatSetBuzzer(bool on) => on ? "set buzzer on" : "set buzzer off";

    /// <inheritdoc />
    public string FormatGetAlarmStatus() => "get alarmStatus";

    /// <inheritdoc />
    public DeviceMessage Parse(string? line)
    {
        var raw = line ?? string.Empty;
        var tokens = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            return new InvalidMessage(raw, "The line is empty.");
        }

        if (tokens[0].Equals("ACK", StringComparison.OrdinalIgnoreCase))
        {
            return ParseAck(raw, tokens);
        }

        if (tokens[0].Equals("RSP", StringComparison.OrdinalIgnoreCase))
        {
            return tokens.Length >= 2
                ? new ResponseMessage(raw, tokens[1..])
                : new InvalidMessage(raw, "The RSP line has no fields.");
        }

        if (tokens[0].Equals("NOTIFY", StringComparison.OrdinalIgnoreCase))
        {
            return ParseNotification(raw, tokens);
        }

        return new InvalidMessage(raw, "The line does not start with ACK, RSP or NOTIFY.");
    }

    /// <inheritdoc />
    public bool TryGetMode(ResponseMessage response, out DeviceMode mode)
    {
        mode = DeviceMode.Unknown;
        if (response.Fields.Count != 1)
        {
            return false;
        }

        // The CLI document says RUNTIMEMODE and SIMULATIONMODE, but the simulator
        // (checked 02-Dec-2026) answers RUNTIME and SIMULATION. Both forms are accepted.
        var word = response.Fields[0];
        if (word.Equals("RUNTIME", StringComparison.OrdinalIgnoreCase)
            || word.Equals("RUNTIMEMODE", StringComparison.OrdinalIgnoreCase))
        {
            mode = DeviceMode.Runtime;
            return true;
        }

        if (word.Equals("SIMULATION", StringComparison.OrdinalIgnoreCase)
            || word.Equals("SIMULATIONMODE", StringComparison.OrdinalIgnoreCase))
        {
            mode = DeviceMode.Simulation;
            return true;
        }

        // Calibration is a real device mode that the software does not drive.
        return word.Equals("CALIBRATION", StringComparison.OrdinalIgnoreCase)
            || word.Equals("CALIBRATIONMODE", StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public bool TryGetTemperatureCelsius(ResponseMessage response, out double celsius)
    {
        celsius = 0;
        if (!TryReadValueAndUnit(response, out var value, out var unit))
        {
            return false;
        }

        if (unit.Equals("C", StringComparison.OrdinalIgnoreCase))
        {
            celsius = value;
            return true;
        }

        if (unit.Equals("F", StringComparison.OrdinalIgnoreCase))
        {
            celsius = UnitConverter.FahrenheitToCelsius(value);
            return true;
        }

        return false;
    }

    /// <inheritdoc />
    public bool TryGetPressureMbar(ResponseMessage response, out double mbar)
    {
        mbar = 0;
        if (!TryReadValueAndUnit(response, out var value, out var unit))
        {
            return false;
        }

        // HPA is accepted because it is the same value as mbar (the simulator window shows hPa).
        if (unit.Equals("MBAR", StringComparison.OrdinalIgnoreCase) || unit.Equals("HPA", StringComparison.OrdinalIgnoreCase))
        {
            mbar = value;
            return true;
        }

        if (unit.Equals("PSI", StringComparison.OrdinalIgnoreCase))
        {
            mbar = UnitConverter.PsiToMbar(value);
            return true;
        }

        return false;
    }

    /// <inheritdoc />
    public bool TryGetAlarmStatus(ResponseMessage response, out AlarmStatus status)
    {
        status = new AlarmStatus(false, false, false);
        var f = response.Fields;
        if (f.Count != 6
            || !f[0].Equals("TMP", StringComparison.OrdinalIgnoreCase)
            || !f[2].Equals("PRS", StringComparison.OrdinalIgnoreCase)
            || !f[4].Equals("SYS_ERROR", StringComparison.OrdinalIgnoreCase)
            || !TryReadFlag(f[1], out var temperature)
            || !TryReadFlag(f[3], out var pressure)
            || !TryReadFlag(f[5], out var systemError))
        {
            return false;
        }

        status = new AlarmStatus(temperature, pressure, systemError);
        return true;
    }

    private static DeviceMessage ParseAck(string raw, string[] tokens)
    {
        if (tokens.Length == 2
            && int.TryParse(tokens[1], NumberStyles.None, CultureInfo.InvariantCulture, out var code))
        {
            return new AckMessage(raw, code);
        }

        return new InvalidMessage(raw, "The ACK line needs exactly one status code.");
    }

    private static DeviceMessage ParseNotification(string raw, string[] tokens)
    {
        if (tokens.Length != 3 || !TryReadFlag(tokens[2], out var flag))
        {
            return new InvalidMessage(raw, "The NOTIFY line needs a subject and a flag of 0 or 1.");
        }

        if (tokens[1].Equals("PRS", StringComparison.OrdinalIgnoreCase))
        {
            return new NotificationMessage(raw, NotificationSubject.Pressure, flag);
        }

        if (tokens[1].Equals("TMP", StringComparison.OrdinalIgnoreCase))
        {
            return new NotificationMessage(raw, NotificationSubject.Temperature, flag);
        }

        if (tokens[1].Equals("SYS_ERROR", StringComparison.OrdinalIgnoreCase))
        {
            return new NotificationMessage(raw, NotificationSubject.SystemError, flag);
        }

        return new InvalidMessage(raw, "The NOTIFY subject is not PRS, TMP or SYS_ERROR.");
    }

    private static bool TryReadValueAndUnit(ResponseMessage response, out double value, out string unit)
    {
        value = 0;
        unit = string.Empty;
        if (response.Fields.Count != 2)
        {
            return false;
        }

        if (!double.TryParse(response.Fields[0], NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            || !double.IsFinite(value))
        {
            return false;
        }

        unit = response.Fields[1];
        return true;
    }

    private static bool TryReadFlag(string text, out bool flag)
    {
        flag = false;
        if (text == "0")
        {
            return true;
        }

        if (text == "1")
        {
            flag = true;
            return true;
        }

        return false;
    }

    private static string Number(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The value must be a real number.");
        }

        return value.ToString(NumberFormat, CultureInfo.InvariantCulture);
    }
}
