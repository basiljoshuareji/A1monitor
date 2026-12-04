namespace A1.Monitor.Infrastructure.Services;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Timing and tolerance settings of the acquisition loop.
/// </summary>
/// <remarks>
/// The defaults suit the real device. Tests use shorter values.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed record AcquisitionOptions
{
    /// <summary>How long one database save may take before it is given up (FR-DAT-05).</summary>
    public TimeSpan DatabaseTimeout { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>While the database is down, how long to wait before trying to save again.</summary>
    public TimeSpan DatabaseRetryInterval { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How many readings in a row that got no reply (timeouts) before the device counts as not answering (the status then shows DISCONNECTED while the port stays open).</summary>
    public int FailuresBeforeNoAnswer { get; init; } = 5;
}
