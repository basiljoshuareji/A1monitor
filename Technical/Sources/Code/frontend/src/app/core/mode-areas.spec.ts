import { modeAreas } from './mode-areas';
import { SampleBuffer } from './sample-buffer';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for finding the simulation areas in the live buffer, which give the darker shade on the
/// live graphs.
/// </summary>
//////////////////////////////////////////////////////////////////////////
describe('modeAreas', () => {
  const t0 = Date.UTC(2026, 11, 4, 9, 0, 0);

  /** Fills a buffer with one reading per second; the callback says whether the manual values were in use for reading i. */
  function fill(count: number, simulation: (i: number) => boolean): SampleBuffer {
    const buffer = new SampleBuffer(Math.max(count, 1));
    for (let i = 0; i < count; i++) {
      buffer.push(t0 + i * 1000, 25, 650, true, true, simulation(i));
    }
    return buffer;
  }

  it('gives no area when the simulation never ran', () => {
    expect(modeAreas(fill(20, () => false), t0, t0 + 20_000)).toEqual([]);
  });

  it('gives one closed area from the first reading with the manual values to the first reading without', () => {
    const areas = modeAreas(fill(30, (i) => i >= 8 && i < 15), t0, t0 + 30_000);

    expect(areas).toEqual([{ from: t0 + 8000, to: t0 + 15_000 }]);
  });

  it('ends an area that is still open at the newest reading', () => {
    const areas = modeAreas(fill(20, (i) => i >= 8), t0, t0 + 25_000);

    expect(areas).toEqual([{ from: t0 + 8000, to: t0 + 19_000 }]);
  });

  it('runs an open area to the right edge when the range ends before the newest reading', () => {
    const areas = modeAreas(fill(20, (i) => i >= 8), t0, t0 + 12_000);

    expect(areas).toEqual([{ from: t0 + 8000, to: t0 + 12_000 }]);
  });

  it('starts at the left edge when the range begins inside a simulation', () => {
    const areas = modeAreas(fill(30, (i) => i < 15), t0 + 5000, t0 + 30_000);

    expect(areas).toEqual([{ from: t0 + 5000, to: t0 + 15_000 }]);
  });

  it('covers the whole range when the simulation began before it and goes on after it', () => {
    const areas = modeAreas(fill(30, () => true), t0 + 5000, t0 + 12_000);

    expect(areas).toEqual([{ from: t0 + 5000, to: t0 + 12_000 }]);
  });

  it('ends at the first reading of the range when the simulation ended right there', () => {
    const areas = modeAreas(fill(30, (i) => i < 5), t0 + 5000, t0 + 30_000);

    expect(areas).toEqual([{ from: t0 + 5000, to: t0 + 5000 }]);
  });

  it('gives two areas for two simulations', () => {
    const areas = modeAreas(fill(40, (i) => (i >= 5 && i < 10) || i >= 20), t0, t0 + 40_000);

    expect(areas).toEqual([
      { from: t0 + 5000, to: t0 + 10_000 },
      { from: t0 + 20_000, to: t0 + 39_000 },
    ]);
  });

  it('ignores simulations outside the range', () => {
    expect(modeAreas(fill(40, (i) => i >= 30), t0, t0 + 20_000)).toEqual([]);
    expect(modeAreas(fill(40, (i) => i >= 5 && i < 10), t0 + 20_000, t0 + 39_000)).toEqual([]);
  });

  it('gives nothing for an empty buffer or an empty range', () => {
    expect(modeAreas(new SampleBuffer(5), t0, t0 + 1000)).toEqual([]);
    expect(modeAreas(fill(10, (i) => i >= 5), t0 + 100_000, t0 + 200_000)).toEqual([]);
  });
});
