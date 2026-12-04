import { SampleBuffer } from './sample-buffer';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the circular buffer that feeds the live graphs.
/// </summary>
//////////////////////////////////////////////////////////////////////////
describe('SampleBuffer', () => {
  it('starts empty', () => {
    const buffer = new SampleBuffer(5);

    expect(buffer.count).toBe(0);
    expect(buffer.newestTime).toBeNull();
    expect(buffer.oldestTime).toBeNull();
  });

  it('keeps readings in order, with index 0 the oldest', () => {
    const buffer = new SampleBuffer(5);
    buffer.push(1000, 20, 600, true, true);
    buffer.push(2000, 21, 610, true, true);

    expect(buffer.count).toBe(2);
    expect(buffer.timeAt(0)).toBe(1000);
    expect(buffer.valueAt(1, 'temperature')).toBe(21);
    expect(buffer.valueAt(1, 'pressure')).toBe(610);
    expect(buffer.newestTime).toBe(2000);
    expect(buffer.oldestTime).toBe(1000);
  });

  it('keeps the Simulation flag of each reading, false by default, and does not mix it with the range flags', () => {
    const buffer = new SampleBuffer(3);
    buffer.push(1000, 25, 650, true, true);
    buffer.push(2000, 55, 650, false, true, true);
    buffer.push(3000, 25, 650, true, true, false);

    expect([0, 1, 2].map((i) => buffer.simulationAt(i))).toEqual([false, true, false]);
    expect(buffer.okAt(1, 'temperature')).toBe(false);
    expect(buffer.okAt(1, 'pressure')).toBe(true);
  });

  it('keeps the Simulation flag with its reading when the buffer wraps around', () => {
    const buffer = new SampleBuffer(2);
    buffer.push(1000, 25, 650, true, true, true);
    buffer.push(2000, 25, 650, true, true, false);
    buffer.push(3000, 25, 650, true, true, true);

    expect([0, 1].map((i) => buffer.simulationAt(i))).toEqual([false, true]);
  });

  it('keeps the backend flags for each quantity separately', () => {
    const buffer = new SampleBuffer(5);
    buffer.push(1000, 55, 650, false, true);
    buffer.push(2000, 25, 1200, true, false);

    expect(buffer.okAt(0, 'temperature')).toBe(false);
    expect(buffer.okAt(0, 'pressure')).toBe(true);
    expect(buffer.okAt(1, 'temperature')).toBe(true);
    expect(buffer.okAt(1, 'pressure')).toBe(false);
  });

  it('ignores a reading that is not newer than the newest, so duplicates cannot appear', () => {
    const buffer = new SampleBuffer(5);

    expect(buffer.push(2000, 20, 600, true, true)).toBe(true);
    expect(buffer.push(2000, 21, 601, true, true)).toBe(false);
    expect(buffer.push(1500, 22, 602, true, true)).toBe(false);
    expect(buffer.count).toBe(1);
  });

  it('ignores values that are not finite numbers', () => {
    const buffer = new SampleBuffer(5);

    expect(buffer.push(1000, Number.NaN, 600, true, true)).toBe(false);
    expect(buffer.push(1000, 20, Number.POSITIVE_INFINITY, true, true)).toBe(false);
    expect(buffer.push(Number.NaN, 20, 600, true, true)).toBe(false);
    expect(buffer.count).toBe(0);
  });

  it('overwrites the oldest reading when it is full and stays in order', () => {
    const buffer = new SampleBuffer(3);
    for (let i = 1; i <= 5; i++) {
      buffer.push(i * 1000, i, i * 10, true, true);
    }

    expect(buffer.count).toBe(3);
    expect([0, 1, 2].map((i) => buffer.timeAt(i))).toEqual([3000, 4000, 5000]);
    expect(buffer.valueAt(0, 'temperature')).toBe(3);
  });

  it('finds the first reading at or after a time', () => {
    const buffer = new SampleBuffer(10);
    [1000, 2000, 3000, 4000].forEach((t) => buffer.push(t, 20, 600, true, true));

    expect(buffer.lowerBound(0)).toBe(0);
    expect(buffer.lowerBound(2000)).toBe(1);
    expect(buffer.lowerBound(2500)).toBe(2);
    expect(buffer.lowerBound(9999)).toBe(4);
  });

  it('finds the right reading after the buffer wrapped around', () => {
    const buffer = new SampleBuffer(4);
    for (let i = 1; i <= 7; i++) {
      buffer.push(i * 1000, i, i, true, true);
    }

    expect(buffer.lowerBound(5500)).toBe(2);
    expect(buffer.timeAt(buffer.lowerBound(5500))).toBe(6000);
  });

  it('can be emptied and used again', () => {
    const buffer = new SampleBuffer(3);
    buffer.push(1000, 20, 600, true, true);

    buffer.clear();

    expect(buffer.count).toBe(0);
    expect(buffer.push(500, 21, 601, true, true)).toBe(true);
  });

  it('refuses an index outside the stored readings', () => {
    const buffer = new SampleBuffer(3);
    buffer.push(1000, 20, 600, true, true);

    expect(() => buffer.timeAt(1)).toThrow(RangeError);
    expect(() => buffer.valueAt(-1, 'pressure')).toThrow(RangeError);
  });

  it('refuses a capacity that is not a whole number of at least 1', () => {
    expect(() => new SampleBuffer(0)).toThrow(RangeError);
    expect(() => new SampleBuffer(2.5)).toThrow(RangeError);
  });

  it('holds 12 hours of one reading per second by default', () => {
    expect(new SampleBuffer().capacity).toBe(43_200);
  });
});
