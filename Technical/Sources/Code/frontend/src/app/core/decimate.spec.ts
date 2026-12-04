import { decimate, gapForRate, minimumGapMs } from './decimate';
import { SampleBuffer } from './sample-buffer';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the point budget of the live graphs: spikes and red stretches stay visible, gaps
/// stay gaps, and zooming in gives finer detail (FR-GRF-04, FR-GRF-06).
/// </summary>
//////////////////////////////////////////////////////////////////////////
describe('decimate', () => {
  const t0 = Date.UTC(2026, 11, 2, 9, 0, 0);

  /** Fills a buffer with one reading per second; the callback decides each value and flag. */
  function fill(count: number, make: (i: number) => { value: number; ok?: boolean }): SampleBuffer {
    const buffer = new SampleBuffer(Math.max(count, 1));
    for (let i = 0; i < count; i++) {
      const { value, ok = true } = make(i);
      buffer.push(t0 + i * 1000, value, 650, ok, true);
    }
    return buffer;
  }

  it('returns every reading when they fit the budget', () => {
    const buffer = fill(10, (i) => ({ value: 20 + i }));

    const points = decimate(buffer, 'temperature', t0, t0 + 20_000, 100);

    expect(points.map((p) => p.value)).toEqual([20, 21, 22, 23, 24, 25, 26, 27, 28, 29]);
  });

  it('returns nothing for an empty range', () => {
    const buffer = fill(10, () => ({ value: 20 }));

    expect(decimate(buffer, 'temperature', t0 + 50_000, t0 + 60_000, 100)).toEqual([]);
    expect(decimate(new SampleBuffer(5), 'temperature', t0, t0 + 1000, 100)).toEqual([]);
  });

  it('keeps the points inside the budget for a long range', () => {
    const buffer = fill(43_200, (i) => ({ value: 20 + (i % 10) }));

    const points = decimate(buffer, 'temperature', t0, t0 + 43_200_000, 1500);

    expect(points.length).toBeLessThanOrEqual(1500 + 750);
    expect(points.length).toBeGreaterThan(500);
    for (let i = 1; i < points.length; i++) {
      expect(points[i].time).toBeGreaterThan(points[i - 1].time);
    }
  });

  it('keeps a short spike visible', () => {
    const buffer = fill(5000, (i) => ({ value: i === 2500 ? 90 : 25 }));

    const points = decimate(buffer, 'temperature', t0, t0 + 5_000_000, 200);

    expect(Math.max(...points.map((p) => p.value))).toBe(90);
    expect(Math.min(...points.map((p) => p.value))).toBe(25);
  });

  it('keeps an out-of-range reading, so a red stretch is never lost', () => {
    const buffer = fill(5000, (i) => ({ value: 25, ok: i !== 1234 }));

    const points = decimate(buffer, 'temperature', t0, t0 + 5_000_000, 200);

    expect(points.some((p) => !p.ok)).toBe(true);
  });

  it('uses the flag of the backend and never compares the value with a limit', () => {
    const buffer = fill(10, (i) => ({ value: 1000 + i, ok: true }));

    const points = decimate(buffer, 'temperature', t0, t0 + 20_000, 100);

    expect(points.every((p) => p.ok)).toBe(true);
  });

  it('breaks the line at a gap in the data', () => {
    const buffer = new SampleBuffer(100);
    for (let i = 0; i < 5; i++) {
      buffer.push(t0 + i * 1000, 25, 650, true, true);
    }
    for (let i = 0; i < 5; i++) {
      buffer.push(t0 + 600_000 + i * 1000, 26, 650, true, true);
    }

    const points = decimate(buffer, 'temperature', t0, t0 + 700_000, 100);

    const breaks = points.filter((p) => Number.isNaN(p.value));
    expect(breaks).toHaveLength(1);
    expect(points).toHaveLength(11);
    expect(600_000 - 4000).toBeGreaterThan(minimumGapMs);
  });

  it('breaks the line at a short gap, such as a quick disconnect and reconnect', () => {
    const buffer = new SampleBuffer(100);
    for (let i = 0; i < 5; i++) {
      buffer.push(t0 + i * 1000, 25, 650, true, true);
    }
    for (let i = 0; i < 5; i++) {
      buffer.push(t0 + 4000 + 14_000 + i * 1000, 26, 650, true, true);
    }

    const points = decimate(buffer, 'temperature', t0, t0 + 60_000, 100);

    expect(points.filter((p) => Number.isNaN(p.value))).toHaveLength(1);
    expect(points).toHaveLength(11);
    expect(points[5].time).toBe(t0 + 4000 + 1);
  });

  it('finds a short gap that is inside a bucket when the range is cut down', () => {
    const buffer = new SampleBuffer(20_000);
    for (let i = 0; i < 3000; i++) {
      const hole = i >= 1500 ? 14_000 : 0;
      buffer.push(t0 + i * 1000 + hole, 25, 650, true, true);
    }

    const points = decimate(buffer, 'temperature', t0, t0 + 4_000_000, 100);

    expect(points.filter((p) => Number.isNaN(p.value))).toHaveLength(1);
  });

  it('does not break the line for readings that are a little closer than the gap limit', () => {
    const buffer = new SampleBuffer(100);
    for (let i = 0; i < 50; i++) {
      buffer.push(t0 + i * (minimumGapMs - 500), 25, 650, true, true);
    }

    const points = decimate(buffer, 'temperature', t0, t0 + 300_000, 100);

    expect(points.some((p) => Number.isNaN(p.value))).toBe(false);
  });

  it('does not break the line at the slowest acquisition rate when the gap follows the rate', () => {
    const buffer = new SampleBuffer(100);
    for (let i = 0; i < 50; i++) {
      buffer.push(t0 + i * 5_000, 25, 650, true, true);
    }

    const points = decimate(buffer, 'temperature', t0, t0 + 300_000, 100, gapForRate(5));

    expect(points.some((p) => Number.isNaN(p.value))).toBe(false);
    expect(points).toHaveLength(50);
  });

  it('gives a gap of three intervals, and never less than the minimum gap', () => {
    expect(gapForRate(1)).toBe(minimumGapMs);
    expect(gapForRate(2)).toBe(minimumGapMs);
    expect(gapForRate(5)).toBe(15_000);
  });

  it('still breaks the line for a real gap at the slowest rate', () => {
    const buffer = new SampleBuffer(100);
    for (let i = 0; i < 20; i++) {
      buffer.push(t0 + i * 5_000 + (i >= 10 ? 60_000 : 0), 25, 650, true, true);
    }

    const points = decimate(buffer, 'temperature', t0, t0 + 300_000, 100, gapForRate(5));

    expect(points.filter((p) => Number.isNaN(p.value))).toHaveLength(1);
  });

  it('does not break the line for the normal spacing of readings', () => {
    const buffer = fill(100, () => ({ value: 25 }));

    const points = decimate(buffer, 'temperature', t0, t0 + 100_000, 20);

    expect(points.some((p) => Number.isNaN(p.value))).toBe(false);
  });

  it('gives finer detail when the range is shorter and the budget is the same', () => {
    const buffer = fill(10_000, (i) => ({ value: 20 + (i % 7) }));
    const wide = decimate(buffer, 'temperature', t0, t0 + 10_000_000, 100);
    const narrow = decimate(buffer, 'temperature', t0, t0 + 400_000, 100);

    const spacing = (points: { time: number }[]) => (points[points.length - 1].time - points[0].time) / (points.length - 1);
    expect(spacing(narrow)).toBeLessThan(spacing(wide) / 5);
  });

  it('only uses readings inside the range', () => {
    const buffer = fill(100, (i) => ({ value: i }));

    const points = decimate(buffer, 'temperature', t0 + 10_000, t0 + 19_000, 100);

    expect(points.map((p) => p.value)).toEqual([10, 11, 12, 13, 14, 15, 16, 17, 18, 19]);
  });

  it('draws the pressure series from the pressure values and flags', () => {
    const buffer = new SampleBuffer(10);
    buffer.push(t0, 25, 1200, true, false);

    const points = decimate(buffer, 'pressure', t0, t0 + 1000, 10);

    expect(points).toEqual([{ time: t0, value: 1200, ok: false }]);
  });

  it('refuses a budget below 2', () => {
    expect(() => decimate(new SampleBuffer(5), 'temperature', t0, t0 + 1, 1)).toThrow(RangeError);
  });
});
