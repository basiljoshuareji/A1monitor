import { SettingsLimits } from './models';
import { formatLimit, validateSimulation, validateThresholds } from './validation';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the UI's first check of input. The messages must be the same words that the backend
/// uses, because the backend repeats the check (NFR-REL-03).
/// </summary>
//////////////////////////////////////////////////////////////////////////
describe('validation', () => {
  const limits: SettingsLimits = {
    temperatureMin: -50,
    temperatureMax: 150,
    pressureMin: 300,
    pressureMax: 1100,
    rateMinSeconds: 1,
    rateMaxSeconds: 5,
    graphWindowMinutes: [60, 360, 720],
  };

  it('accepts valid limits', () => {
    expect(validateThresholds('temperature', 15, 50, limits)).toEqual([]);
    expect(validateThresholds('pressure', 300, 1100, limits)).toEqual([]);
  });

  it('says that the low limit must be lower than the high limit, in the backend wording', () => {
    expect(validateThresholds('temperature', 40, 20, limits)).toEqual(['The low temperature limit must be lower than the high temperature limit.']);
    expect(validateThresholds('pressure', 900, 900, limits)).toEqual(['The low pressure limit must be lower than the high pressure limit.']);
  });

  it('refuses limits outside the measuring range, in the backend wording', () => {
    expect(validateThresholds('temperature', -60, 40, limits)).toEqual(['The low temperature limit must be between -50 and 150 °C.']);
    expect(validateThresholds('pressure', 400, 1200, limits)).toEqual(['The high pressure limit must be between 300 and 1100 mbar.']);
  });

  it('refuses values that are not numbers', () => {
    expect(validateThresholds('temperature', Number.NaN, 40, limits)).toEqual(['The low temperature limit must be a real number.']);
    expect(validateThresholds('pressure', 400, Number.POSITIVE_INFINITY, limits)).toEqual(['The high pressure limit must be a real number.']);
  });

  it('reports a problem with each limit instead of only the first', () => {
    expect(validateThresholds('temperature', -80, 500, limits)).toHaveLength(2);
  });

  it('checks manual simulation values against the measuring range', () => {
    expect(validateSimulation(23.5, 650, limits)).toEqual([]);
    expect(validateSimulation(500, 50, limits)).toEqual([
      'The temperature must be between -50 and 150 °C.',
      'The pressure must be between 300 and 1100 mbar.',
    ]);
    expect(validateSimulation(Number.NaN, 650, limits)).toEqual(['The temperature must be a real number.']);
  });

  it('writes numbers with at most one decimal place', () => {
    expect(formatLimit(-50)).toBe('-50');
    expect(formatLimit(15)).toBe('15');
    expect(formatLimit(0.55)).toBe('0.6');
    expect(formatLimit(1100.04)).toBe('1100');
  });

  it('never uses technical words in a message', () => {
    const all = [
      ...validateThresholds('temperature', Number.NaN, 40, limits),
      ...validateThresholds('pressure', 900, 400, limits),
      ...validateSimulation(500, 50, limits),
    ].join(' ');

    expect(all).not.toMatch(/exception|null|undefined|NaN|error code/i);
  });
});
