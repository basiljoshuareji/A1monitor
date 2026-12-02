import { AlarmEvent } from './models';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Plain-word texts for alarms and times (FR-ALM-02).
/// </summary>
/// <remarks>
/// For example "Temperature below the low limit: 12.4 °C is below 15.0 °C". The cause is always
/// stated: which quantity, which limit, the value and the limit. Pure logic, no browser calls.
/// </remarks>
//////////////////////////////////////////////////////////////////////////

/// <summary>
/// Gives the unit of an alarm's quantity.
/// </summary>
/// <returns>"°C" for temperature, "mbar" for pressure.</returns>
/// <param name="alarm">The alarm.</param>
/// <Exceptions>None.</Exceptions>
export function unitOf(alarm: AlarmEvent): string {
  return alarm.quantity === 'Temperature' ? '°C' : 'mbar';
}

/// <summary>
/// Describes an alarm with its cause.
/// </summary>
/// <returns>For example "Temperature below the low limit: 12.4 °C is below 15.0 °C".</returns>
/// <param name="alarm">The alarm.</param>
/// <Exceptions>None.</Exceptions>
export function describeAlarm(alarm: AlarmEvent): string {
  const unit = unitOf(alarm);
  const value = alarm.value.toFixed(1);
  const limit = alarm.limit.toFixed(1);
  return alarm.type === 'Low'
    ? `${alarm.quantity} below the low limit: ${value} ${unit} is below ${limit} ${unit}`
    : `${alarm.quantity} above the high limit: ${value} ${unit} is above ${limit} ${unit}`;
}

/// <summary>
/// Writes how long an alarm lasted, or how long it has lasted so far.
/// </summary>
/// <returns>For example "45 s", "3 min 20 s" or "1 h 5 min".</returns>
/// <param name="startIso">The start time (ISO 8601, UTC).</param>
/// <param name="endIso">The end time, or null while the alarm is active.</param>
/// <param name="nowMs">The current time in milliseconds, used while the alarm is active.</param>
/// <Exceptions>None.</Exceptions>
export function describeDuration(startIso: string, endIso: string | null, nowMs: number): string {
  const end = endIso === null ? nowMs : Date.parse(endIso);
  const seconds = Math.max(0, Math.round((end - Date.parse(startIso)) / 1000));
  if (seconds < 60) {
    return `${seconds} s`;
  }
  const minutes = Math.floor(seconds / 60);
  if (minutes < 60) {
    return `${minutes} min ${seconds % 60} s`;
  }
  return `${Math.floor(minutes / 60)} h ${minutes % 60} min`;
}

/// <summary>
/// Writes a time of day for the screen.
/// </summary>
/// <returns>For example "09:15:03".</returns>
/// <param name="iso">The time (ISO 8601, UTC); shown in the user's local time.</param>
/// <Exceptions>None.</Exceptions>
export function timeOfDay(iso: string): string {
  const date = new Date(iso);
  const two = (n: number) => String(n).padStart(2, '0');
  return `${two(date.getHours())}:${two(date.getMinutes())}:${two(date.getSeconds())}`;
}
