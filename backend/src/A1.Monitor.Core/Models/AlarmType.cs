namespace A1.Monitor.Core.Models;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Which limit an alarm broke.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public enum AlarmType
{
    /// <summary>The value fell below the low limit.</summary>
    Low = 0,

    /// <summary>The value rose above the high limit.</summary>
    High = 1,
}
