import { SettingsLimits } from './models';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The UI's own first check of user input, in plain words (FR-THR-03, FR-SIM-02).
/// </summary>
/// <remarks>
/// The rules and the wording match the backend's SettingsValidator, and the limits come from the
/// backend (GET /api/settings), so both sides always agree. The UI checks first so the user gets
/// an answer at once; the backend checks again and has the last word (NFR-REL-03). Messages never
/// use technical terms. Pure logic, no browser calls.
/// </remarks>
//////////////////////////////////////////////////////////////////////////

/// <summary>
/// Writes a number the way the messages show it: at most one decimal place.
/// </summary>
/// <returns>For example "-50", "15" or "0.5".</returns>
/// <param name="value">The number.</param>
/// <Exceptions>None.</Exceptions>
export function formatLimit(value: number): string {
  return String(Number(value.toFixed(1)));
}

/// <summary>
/// Checks a low and a high limit of one quantity.
/// </summary>
/// <returns>A list of plain-word messages; empty when the limits are valid.</returns>
/// <param name="quantity">"temperature" or "pressure".</param>
/// <param name="low">The low limit.</param>
/// <param name="high">The high limit.</param>
/// <param name="limits">The measuring range from the backend.</param>
/// <Exceptions>None.</Exceptions>
export function validateThresholds(
  quantity: 'temperature' | 'pressure',
  low: number,
  high: number,
  limits: SettingsLimits,
): string[] {
  const min = quantity === 'temperature' ? limits.temperatureMin : limits.pressureMin;
  const max = quantity === 'temperature' ? limits.temperatureMax : limits.pressureMax;
  const unit = quantity === 'temperature' ? '°C' : 'mbar';
  const errors: string[] = [];
  errors.push(...checkRange(`The low ${quantity} limit`, low, min, max, unit));
  errors.push(...checkRange(`The high ${quantity} limit`, high, min, max, unit));
  if (errors.length === 0 && low >= high) {
    errors.push(`The low ${quantity} limit must be lower than the high ${quantity} limit.`);
  }
  return errors;
}

/// <summary>
/// Checks a manual temperature and pressure for Simulation mode.
/// </summary>
/// <returns>A list of plain-word messages; empty when both values are valid.</returns>
/// <param name="temperature">The temperature in degrees Celsius.</param>
/// <param name="pressure">The pressure in mbar.</param>
/// <param name="limits">The measuring range from the backend.</param>
/// <Exceptions>None.</Exceptions>
export function validateSimulation(temperature: number, pressure: number, limits: SettingsLimits): string[] {
  return [
    ...checkRange('The temperature', temperature, limits.temperatureMin, limits.temperatureMax, '°C'),
    ...checkRange('The pressure', pressure, limits.pressureMin, limits.pressureMax, 'mbar'),
  ];
}

/// <summary>
/// Checks one value against a range.
/// </summary>
/// <returns>An empty list, or one plain-word message.</returns>
/// <param name="label">The start of the message, for example "The low temperature limit".</param>
/// <param name="value">The value.</param>
/// <param name="min">The lowest allowed value.</param>
/// <param name="max">The highest allowed value.</param>
/// <param name="unit">The unit shown in the message.</param>
/// <Exceptions>None.</Exceptions>
function checkRange(label: string, value: number, min: number, max: number, unit: string): string[] {
  if (!Number.isFinite(value)) {
    return [`${label} must be a real number.`];
  }
  if (value < min || value > max) {
    return [`${label} must be between ${formatLimit(min)} and ${formatLimit(max)} ${unit}.`];
  }
  return [];
}
