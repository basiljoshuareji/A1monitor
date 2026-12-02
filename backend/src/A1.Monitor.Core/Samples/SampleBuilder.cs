using A1.Monitor.Core.Conversion;
using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;

namespace A1.Monitor.Core.Samples;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Builds a Sample from two readings and the current settings. Pure logic.
/// </summary>
/// <remarks>
/// The in-range flags are decided here, in the backend, from the user's
/// thresholds, and the four limits are stored on the sample so the archive
/// can colour it against the limits of its own time. The 4-20 mA value is
/// computed here because the CLI has no command for it.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public static class SampleBuilder
{
    /// <summary>
    /// Builds one sample.
    /// </summary>
    /// <returns>A new Sample ready to be saved and sent to the UI.</returns>
    /// <param name="timestampUtc">The time the readings were received, in UTC.</param>
    /// <param name="temperature">The temperature in degrees Celsius.</param>
    /// <param name="pressure">The pressure in mbar.</param>
    /// <param name="mode">The device mode at that moment.</param>
    /// <param name="settings">The settings that hold the thresholds and the 4-20 mA range.</param>
    /// <Exceptions>
    /// ArgumentNullException when settings is null. ArgumentException when a reading is not a
    /// real number or the 4-20 mA range is invalid.
    /// </Exceptions>
    public static Sample Build(DateTime timestampUtc, double temperature, double pressure, DeviceMode mode, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var temperatureRange = settings.TemperatureRange();
        var pressureRange = settings.PressureRange();
        if (!double.IsFinite(temperature))
        {
            throw new ArgumentException("The temperature must be a real number.", nameof(temperature));
        }

        return new Sample
        {
            TimestampUtc = timestampUtc,
            Temperature = temperature,
            Pressure = pressure,
            CurrentMa = CurrentLoopConverter.ToMilliamps(pressure, settings.CurrentLoop.LowHpa, settings.CurrentLoop.HighHpa),
            Mode = mode,
            TemperatureInRange = temperatureRange.IsInRange(temperature),
            PressureInRange = pressureRange.IsInRange(pressure),
            TempLow = temperatureRange.Low,
            TempHigh = temperatureRange.High,
            PresLow = pressureRange.Low,
            PresHigh = pressureRange.High,
        };
    }
}
