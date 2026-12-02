namespace A1.Monitor.Core.Models;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A low and a high limit for one measured quantity.
/// </summary>
/// <remarks>
/// A value is in range when Low &lt;= value &lt;= High. The type holds no
/// I/O so it can be unit tested directly. It does not validate Low &lt; High;
/// that is the job of the settings validator.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed record ThresholdRange(double Low, double High)
{
    /// <summary>
    /// Tells whether a value lies inside the range, limits included.
    /// </summary>
    /// <returns>True when the value is in range; false when it is outside or not a number.</returns>
    /// <param name="value">The measured value.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    /// <remarks>
    /// NaN is never in range, so a failed measurement always counts as a problem.
    /// </remarks>
    public bool IsInRange(double value)
    {
        return value >= Low && value <= High;
    }

    /// <summary>
    /// Tells whether a value is below the low limit.
    /// </summary>
    /// <returns>True when the value is below the low limit.</returns>
    /// <param name="value">The measured value.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    public bool IsBelowLow(double value)
    {
        return value < Low;
    }

    /// <summary>
    /// Tells whether a value is above the high limit.
    /// </summary>
    /// <returns>True when the value is above the high limit.</returns>
    /// <param name="value">The measured value.</param>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    public bool IsAboveHigh(double value)
    {
        return value > High;
    }
}
