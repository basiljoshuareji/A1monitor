namespace A1.Monitor.Core.Conversion;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Converts a pressure to a 4-20 mA current-loop value.
/// </summary>
/// <remarks>
/// Linear: mA = 4 + (p - low) / (high - low) * 16. With the default range
/// 300 to 1100 mbar, 300 = 4 mA, 650 = 11 mA and 1100 = 20 mA. The range is
/// a parameter because it is provisional until the firmware range is known.
/// The CLI has no mA command, so the backend computes the value itself.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public static class CurrentLoopConverter
{
    /// <summary>The current at the low end of the range.</summary>
    public const double MinMilliamps = 4.0;

    /// <summary>The current at the high end of the range.</summary>
    public const double MaxMilliamps = 20.0;

    /// <summary>
    /// Converts a pressure to milliamps, limited to 4 to 20 mA.
    /// </summary>
    /// <returns>The current in mA, never below 4 and never above 20.</returns>
    /// <param name="pressure">The pressure in mbar (the same value as hPa).</param>
    /// <param name="lowPressure">The pressure that gives 4 mA.</param>
    /// <param name="highPressure">The pressure that gives 20 mA.</param>
    /// <Exceptions>
    /// ArgumentException when lowPressure is not less than highPressure, or when a value is not a number.
    /// </Exceptions>
    /// <remarks>
    /// A pressure outside the range is clamped, so the result is always a
    /// legal loop current. NaN is refused instead of being hidden.
    /// </remarks>
    public static double ToMilliamps(double pressure, double lowPressure, double highPressure)
    {
        if (!double.IsFinite(pressure))
        {
            throw new ArgumentException("The pressure must be a real number.", nameof(pressure));
        }

        if (!double.IsFinite(lowPressure) || !double.IsFinite(highPressure) || lowPressure >= highPressure)
        {
            throw new ArgumentException("The low pressure must be less than the high pressure.", nameof(lowPressure));
        }

        var fraction = (pressure - lowPressure) / (highPressure - lowPressure);
        var milliamps = MinMilliamps + (fraction * (MaxMilliamps - MinMilliamps));
        return Math.Clamp(milliamps, MinMilliamps, MaxMilliamps);
    }
}
