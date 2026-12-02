using A1.Monitor.Core.Models;

namespace A1.Monitor.Core.Alarms;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// One start or end of an alarm, as reported by the AlarmEngine.
/// </summary>
/// <remarks>
/// Alarm is the engine's own object. After the alarm is saved, the database
/// key is on the same object, so the later Ended change can update the same row.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed record AlarmChange(AlarmChangeKind Kind, AlarmEvent Alarm);
