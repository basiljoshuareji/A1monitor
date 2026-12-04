import { constantLimits, limitSteps, toDisplayPoints } from './archive-points';
import { ArchivePoint } from './models';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the conversion of archive points into graph points and for the limit lines
/// (FR-DAT-03, FR-DAT-04, FR-DAT-06). The colour must come from the backend's flags.
/// </summary>
//////////////////////////////////////////////////////////////////////////
describe('archive points', () => {
  const start = Date.parse('2026-12-03T05:00:00Z');
  const point = (offsetSeconds: number, overrides: Partial<ArchivePoint> = {}): ArchivePoint => ({
    timestampUtc: new Date(start + offsetSeconds * 1000).toISOString(),
    count: 1,
    temperatureMin: 25,
    temperatureAvg: 25,
    temperatureMax: 25,
    pressureMin: 650,
    pressureAvg: 650,
    pressureMax: 650,
    temperatureInRange: true,
    pressureInRange: true,
    tempLow: 15,
    tempHigh: 50,
    presLow: 500,
    presHigh: 1100,
    simulation: false,
    ...overrides,
  });

  describe('toDisplayPoints', () => {
    it('returns nothing for an empty answer', () => {
      expect(toDisplayPoints([], 'temperature')).toEqual([]);
    });

    it('turns a single reading into one point with the average and the backend flag', () => {
      const points = toDisplayPoints([point(0, { temperatureAvg: 26.5, temperatureInRange: false })], 'temperature');

      expect(points).toEqual([{ time: start, value: 26.5, ok: false }]);
    });

    it('reads the pressure columns for the pressure graph', () => {
      const points = toDisplayPoints([point(0, { pressureAvg: 700, pressureInRange: false })], 'pressure');

      expect(points).toEqual([{ time: start, value: 700, ok: false }]);
    });

    it('turns a bucket into its lowest and its highest value, so a spike stays visible', () => {
      const points = toDisplayPoints([point(0, { count: 40, temperatureMin: 24, temperatureAvg: 30, temperatureMax: 55 })], 'temperature');

      expect(points.map((p) => p.value)).toEqual([24, 55]);
      expect(points[1].time).toBe(points[0].time + 1);
    });

    it('breaks the line where data is missing for a long time', () => {
      const readings = Array.from({ length: 20 }, (_, i) => point(i));
      const points = toDisplayPoints([...readings, point(3600)], 'temperature');

      expect(points).toHaveLength(22);
      expect(Number.isNaN(points[20].value)).toBe(true);
      expect(points[21].value).toBe(25);
    });

    it('breaks the line at a short gap, such as a quick disconnect and reconnect', () => {
      const readings = Array.from({ length: 20 }, (_, i) => point(i));
      const points = toDisplayPoints([...readings, point(19 + 14)], 'temperature');

      expect(points).toHaveLength(22);
      expect(Number.isNaN(points[20].value)).toBe(true);
    });

    it('does not break the line between readings that follow each other', () => {
      const points = toDisplayPoints([point(0), point(1), point(2)], 'temperature');

      expect(points.every((p) => !Number.isNaN(p.value))).toBe(true);
    });
  });

  describe('constantLimits', () => {
    it('returns null for an empty answer', () => {
      expect(constantLimits([], 'temperature')).toBeNull();
    });

    it('returns the limits when they are the same everywhere', () => {
      expect(constantLimits([point(0), point(1)], 'temperature')).toEqual({ low: 15, high: 50 });
      expect(constantLimits([point(0), point(1)], 'pressure')).toEqual({ low: 500, high: 1100 });
    });

    it('returns null when the limits changed inside the range', () => {
      expect(constantLimits([point(0), point(1, { tempHigh: 40 })], 'temperature')).toBeNull();
    });

    it('looks only at the limits of the chosen quantity', () => {
      expect(constantLimits([point(0), point(1, { tempHigh: 40 })], 'pressure')).toEqual({ low: 500, high: 1100 });
    });
  });

  describe('limitSteps', () => {
    it('returns nothing for an empty answer', () => {
      expect(limitSteps([], 'temperature')).toEqual([]);
    });

    it('returns one step when the limits are the same everywhere', () => {
      expect(limitSteps([point(0), point(1), point(2)], 'temperature')).toEqual([{ time: start, low: 15, high: 50 }]);
    });

    it('adds a step where a limit changed', () => {
      const steps = limitSteps([point(0), point(1), point(2, { tempHigh: 40 }), point(3, { tempHigh: 40 })], 'temperature');

      expect(steps).toEqual([
        { time: start, low: 15, high: 50 },
        { time: start + 2000, low: 15, high: 40 },
      ]);
    });

    it('looks only at the limits of the chosen quantity', () => {
      expect(limitSteps([point(0), point(1, { tempHigh: 40 })], 'pressure')).toHaveLength(1);
    });
  });
});
