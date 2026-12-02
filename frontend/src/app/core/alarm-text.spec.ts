import { describeAlarm, describeDuration, timeOfDay, unitOf } from './alarm-text';
import { AlarmEvent } from './models';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the plain-word alarm texts (FR-ALM-02): the cause is always stated.
/// </summary>
//////////////////////////////////////////////////////////////////////////
describe('alarm text', () => {
  const alarm = (overrides: Partial<AlarmEvent>): AlarmEvent => ({
    id: 1,
    startUtc: '2026-12-02T09:00:00Z',
    endUtc: null,
    quantity: 'Temperature',
    type: 'Low',
    value: 12.4,
    limit: 15,
    acknowledged: false,
    ...overrides,
  });

  it('states the cause of a low temperature alarm', () => {
    expect(describeAlarm(alarm({}))).toBe('Temperature below the low limit: 12.4 °C is below 15.0 °C');
  });

  it('states the cause of a high pressure alarm', () => {
    expect(describeAlarm(alarm({ quantity: 'Pressure', type: 'High', value: 1150, limit: 1100 }))).toBe(
      'Pressure above the high limit: 1150.0 mbar is above 1100.0 mbar',
    );
  });

  it('knows the unit of each quantity', () => {
    expect(unitOf(alarm({}))).toBe('°C');
    expect(unitOf(alarm({ quantity: 'Pressure' }))).toBe('mbar');
  });

  it('writes how long an alarm lasted', () => {
    const start = '2026-12-02T09:00:00Z';

    expect(describeDuration(start, '2026-12-02T09:00:45Z', 0)).toBe('45 s');
    expect(describeDuration(start, '2026-12-02T09:03:20Z', 0)).toBe('3 min 20 s');
    expect(describeDuration(start, '2026-12-02T10:05:00Z', 0)).toBe('1 h 5 min');
  });

  it('counts up to now while the alarm is active, and never goes negative', () => {
    const start = '2026-12-02T09:00:00Z';

    expect(describeDuration(start, null, Date.parse('2026-12-02T09:00:30Z'))).toBe('30 s');
    expect(describeDuration(start, null, Date.parse('2026-12-02T08:59:00Z'))).toBe('0 s');
  });

  it('writes a time of day with two digits for each part', () => {
    const iso = new Date(2026, 11, 2, 9, 5, 3).toISOString();

    expect(timeOfDay(iso)).toBe('09:05:03');
  });
});
