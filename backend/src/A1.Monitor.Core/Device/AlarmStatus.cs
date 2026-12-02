namespace A1.Monitor.Core.Device;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The device's own alarm flags, from "get alarmStatus".
/// </summary>
/// <remarks>
/// These are what the firmware reports. The software's alarms are decided
/// in the backend (AlarmEngine); these flags are shown and logged only.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed record AlarmStatus(bool Temperature, bool Pressure, bool SystemError);
