namespace A1.Monitor.Core.Alarms;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Whether an alarm event has just started or just ended.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public enum AlarmChangeKind
{
    /// <summary>The value went out of range.</summary>
    Started = 0,

    /// <summary>The value came back in range (or the monitoring stopped).</summary>
    Ended = 1,
}
