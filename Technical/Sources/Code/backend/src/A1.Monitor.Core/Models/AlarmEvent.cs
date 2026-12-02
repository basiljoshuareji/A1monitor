namespace A1.Monitor.Core.Models;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// One alarm: from the moment a value left its range until it came back.
/// </summary>
/// <remarks>
/// Stored in the Alarms table. EndUtc stays null while the alarm is active.
/// There is one row per event, not one per sample.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public class AlarmEvent
{
    /// <summary>Database key.</summary>
    public long Id { get; set; }

    /// <summary>Time the value went out of range, in UTC.</summary>
    public DateTime StartUtc { get; set; }

    /// <summary>Time the value came back in range, in UTC; null while the alarm is active.</summary>
    public DateTime? EndUtc { get; set; }

    /// <summary>The quantity that caused the alarm.</summary>
    public AlarmQuantity Quantity { get; set; }

    /// <summary>The limit that was broken.</summary>
    public AlarmType Type { get; set; }

    /// <summary>The value that started the alarm.</summary>
    public double Value { get; set; }

    /// <summary>The limit that the value broke.</summary>
    public double Limit { get; set; }

    /// <summary>True once the user has acknowledged the alarm.</summary>
    public bool Acknowledged { get; set; }
}
