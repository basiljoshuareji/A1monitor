import { DisplayPoint } from './decimate';
import { splitByFlag } from './split-series';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the green and red parts of a graph line (FR-GRF-04). The colour must come from the
/// backend's flag, so a value is never compared with a limit.
/// </summary>
//////////////////////////////////////////////////////////////////////////
describe('splitByFlag', () => {
  const point = (time: number, value: number, ok: boolean): DisplayPoint => ({ time, value, ok });
  const values = (entries: [number, number | null, number][]) => entries.map((e) => e[1]);

  it('puts a line of good points entirely in the in-range series', () => {
    const { inRange, outOfRange } = splitByFlag([point(1, 20, true), point(2, 21, true), point(3, 22, true)]);

    expect(values(inRange)).toEqual([20, 21, 22]);
    expect(values(outOfRange)).toEqual([null, null, null]);
  });

  it('colours a segment by the flag of its end point and joins the parts without a gap', () => {
    const { inRange, outOfRange } = splitByFlag([point(1, 25, true), point(2, 55, false), point(3, 56, false), point(4, 25, true)]);

    expect(values(inRange)).toEqual([null, null, 56, 25]);
    expect(values(outOfRange)).toEqual([25, 55, 56, null]);
  });

  it('shows one bad point between good ones as a short red piece', () => {
    const { outOfRange } = splitByFlag([point(1, 25, true), point(2, 60, false), point(3, 25, true)]);

    expect(values(outOfRange)).toEqual([25, 60, null]);
  });

  it('breaks both lines at a gap', () => {
    const { inRange, outOfRange } = splitByFlag([point(1, 25, true), point(2, Number.NaN, true), point(3, 26, true), point(4, 27, true)]);

    expect(values(inRange)).toEqual([null, null, 26, 27]);
    expect(values(outOfRange)).toEqual([null, null, null, null]);
  });

  it('uses only the backend flag, never the size of the value', () => {
    const { inRange, outOfRange } = splitByFlag([point(1, 9999, true), point(2, -9999, true)]);

    expect(values(inRange)).toEqual([9999, -9999]);
    expect(values(outOfRange)).toEqual([null, null]);
  });

  it('keeps the time and the flag on every entry', () => {
    const { inRange, outOfRange } = splitByFlag([point(10, 20, true), point(20, 21, true)]);

    expect(inRange.map((e) => e[0])).toEqual([10, 20]);
    expect(inRange.every((e) => e[2] === 1)).toBe(true);
    expect(outOfRange.every((e) => e[2] === 0)).toBe(true);
  });

  it('copes with no points and with one point', () => {
    expect(splitByFlag([])).toEqual({ inRange: [], outOfRange: [] });
    expect(splitByFlag([point(1, 20, true)]).inRange[0][1]).toBeNull();
  });
});
