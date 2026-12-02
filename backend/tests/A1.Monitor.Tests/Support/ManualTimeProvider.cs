namespace A1.Monitor.Tests.Support;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A clock that only moves when a test moves it, so time-based behaviour is repeatable.
/// </summary>
//////////////////////////////////////////////////////////////////////////
internal sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset _now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Gives the current manual time.
    /// </summary>
    /// <returns>The manual time in UTC.</returns>
    /// <Exceptions>None.</Exceptions>
    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>
    /// Moves the clock forward.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="amount">How far to move.</param>
    /// <Exceptions>None.</Exceptions>
    public void Advance(TimeSpan amount)
    {
        _now += amount;
    }
}
