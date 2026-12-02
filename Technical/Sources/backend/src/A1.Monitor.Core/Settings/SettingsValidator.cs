using System.Globalization;
using A1.Monitor.Core.Models;

namespace A1.Monitor.Core.Settings;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Checks settings and user input. Pure logic with no I/O.
/// </summary>
/// <remarks>
/// Rules: values are real numbers, inside the sensor range, low is less
/// than high, the acquisition rate is 1 to 5 seconds, the graph window is
/// 1 h, 6 h or 12 h. The UI checks first and the backend checks again
/// (NFR-REL-03). Messages are plain words for the user.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public static class SettingsValidator
{
    /// <summary>The allowed live graph windows in minutes (1 h, 6 h, 12 h).</summary>
    public static readonly IReadOnlyList<int> AllowedWindowMinutes = new[] { 60, 360, 720 };

    /// <summary>
    /// Checks a complete settings object.
    /// </summary>
    /// <returns>A result that lists every problem found.</returns>
    /// <param name="settings">The settings to check.</param>
    /// <Exceptions>
    /// ArgumentNullException when settings is null.
    /// </Exceptions>
    public static SettingsValidationResult Validate(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var result = new SettingsValidationResult();
        ValidateRate(settings.AcquisitionRateSeconds, result);
        ValidateTemperature(settings.Temperature.Low, settings.Temperature.High, result);
        ValidatePressure(settings.Pressure.Low, settings.Pressure.High, result);
        ValidateCurrentLoop(settings.CurrentLoop.LowHpa, settings.CurrentLoop.HighHpa, result);

        if (!AllowedWindowMinutes.Contains(settings.Display.GraphWindowMinutes))
        {
            result.Add("The graph window must be 1 hour, 6 hours or 12 hours.");
        }

        foreach (var error in ValidateConnection(settings.Connection).Errors)
        {
            result.Add(error);
        }

        return result;
    }

    /// <summary>
    /// Checks the serial port parameters (FR-CONN-01).
    /// </summary>
    /// <returns>A result that lists every problem found.</returns>
    /// <param name="connection">The parameters to check.</param>
    /// <Exceptions>
    /// ArgumentNullException when connection is null.
    /// </Exceptions>
    /// <remarks>
    /// An empty port name is not an error here: the serial adapter asks the
    /// user to choose a port, and the mock device ignores the port.
    /// </remarks>
    public static SettingsValidationResult ValidateConnection(ConnectionSettings connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var result = new SettingsValidationResult();
        if (connection.BaudRate <= 0)
        {
            result.Add("The baud rate must be a positive number.");
        }

        if (connection.DataBits < 5 || connection.DataBits > 8)
        {
            result.Add("Data bits must be between 5 and 8.");
        }

        return result;
    }

    /// <summary>
    /// Checks the temperature limits.
    /// </summary>
    /// <returns>A result that lists every problem found.</returns>
    /// <param name="low">The low limit in degrees Celsius.</param>
    /// <param name="high">The high limit in degrees Celsius.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    public static SettingsValidationResult ValidateTemperatureLimits(double low, double high)
    {
        var result = new SettingsValidationResult();
        ValidateTemperature(low, high, result);
        return result;
    }

    /// <summary>
    /// Checks the pressure limits.
    /// </summary>
    /// <returns>A result that lists every problem found.</returns>
    /// <param name="low">The low limit in mbar.</param>
    /// <param name="high">The high limit in mbar.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    public static SettingsValidationResult ValidatePressureLimits(double low, double high)
    {
        var result = new SettingsValidationResult();
        ValidatePressure(low, high, result);
        return result;
    }

    /// <summary>
    /// Checks the acquisition rate.
    /// </summary>
    /// <returns>A result that lists every problem found.</returns>
    /// <param name="seconds">The polling interval in seconds.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    public static SettingsValidationResult ValidateAcquisitionRate(int seconds)
    {
        var result = new SettingsValidationResult();
        ValidateRate(seconds, result);
        return result;
    }

    /// <summary>
    /// Checks a manual temperature for Simulation mode (FR-SIM-02).
    /// </summary>
    /// <returns>A result that lists every problem found.</returns>
    /// <param name="value">The temperature in degrees Celsius.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    public static SettingsValidationResult ValidateSimulationTemperature(double value)
    {
        var result = new SettingsValidationResult();
        CheckRange("The temperature", value, SensorLimits.TemperatureMinC, SensorLimits.TemperatureMaxC, "°C", result);
        return result;
    }

    /// <summary>
    /// Checks a manual pressure for Simulation mode (FR-SIM-02).
    /// </summary>
    /// <returns>A result that lists every problem found.</returns>
    /// <param name="value">The pressure in mbar.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    public static SettingsValidationResult ValidateSimulationPressure(double value)
    {
        var result = new SettingsValidationResult();
        CheckRange("The pressure", value, SensorLimits.PressureMinHpa, SensorLimits.PressureMaxHpa, "mbar", result);
        return result;
    }

    private static void ValidateRate(int seconds, SettingsValidationResult result)
    {
        if (seconds < SensorLimits.RateMinSeconds || seconds > SensorLimits.RateMaxSeconds)
        {
            result.Add($"The acquisition rate must be between {SensorLimits.RateMinSeconds} and {SensorLimits.RateMaxSeconds} seconds.");
        }
    }

    private static void ValidateTemperature(double low, double high, SettingsValidationResult result)
    {
        CheckLimits("temperature", low, high, SensorLimits.TemperatureMinC, SensorLimits.TemperatureMaxC, "°C", result);
    }

    private static void ValidatePressure(double low, double high, SettingsValidationResult result)
    {
        CheckLimits("pressure", low, high, SensorLimits.PressureMinHpa, SensorLimits.PressureMaxHpa, "mbar", result);
    }

    private static void ValidateCurrentLoop(double low, double high, SettingsValidationResult result)
    {
        if (!double.IsFinite(low) || !double.IsFinite(high))
        {
            result.Add("The 4-20 mA pressure range must use real numbers.");
        }
        else if (low >= high)
        {
            result.Add("For the 4-20 mA range, the pressure for 4 mA must be lower than the pressure for 20 mA.");
        }
    }

    private static void CheckLimits(string name, double low, double high, double min, double max, string unit, SettingsValidationResult result)
    {
        var before = result.Errors.Count;
        CheckRange($"The low {name} limit", low, min, max, unit, result);
        CheckRange($"The high {name} limit", high, min, max, unit, result);

        if (result.Errors.Count == before && low >= high)
        {
            result.Add($"The low {name} limit must be lower than the high {name} limit.");
        }
    }

    private static void CheckRange(string label, double value, double min, double max, string unit, SettingsValidationResult result)
    {
        if (!double.IsFinite(value))
        {
            result.Add($"{label} must be a real number.");
        }
        else if (value < min || value > max)
        {
            var text = string.Create(CultureInfo.InvariantCulture, $"{label} must be between {min:0.#} and {max:0.#} {unit}.");
            result.Add(text);
        }
    }
}
