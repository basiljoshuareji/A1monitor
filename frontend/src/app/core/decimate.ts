import { SampleBuffer } from './sample-buffer';
import { Quantity } from './models';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Reduces a time range of the live buffer to a point budget for drawing.
/// </summary>
/// <remarks>
/// A 12 hour window holds up to 43,200 readings, far more than a graph can show. The range is
/// cut into equal buckets, and each bucket keeps its lowest reading, its highest reading and the
/// first reading that was out of range, so a short spike and every red stretch stay visible.
/// Zooming in asks for a shorter range with the same budget, so finer detail appears
/// (FR-GRF-06). A gap in the data (the device was disconnected) becomes a break in the line
/// instead of a straight line across the gap. The colour is taken from the flags that the backend
/// decided; limits are never re-checked here. Pure logic, no browser calls.
/// </remarks>
//////////////////////////////////////////////////////////////////////////

/** One point to draw. A point whose value is NaN is a break in the line. */
export interface DisplayPoint {
  time: number;
  value: number;
  ok: boolean;
}

/** The shortest gap, in milliseconds, that is drawn as a break in the line. */
export const minimumGapMs = 30_000;

/// <summary>
/// Cuts a time range of the buffer down to about maxPoints points.
/// </summary>
/// <returns>Points in time order, with a NaN point wherever the line must break.</returns>
/// <param name="buffer">The live readings.</param>
/// <param name="quantity">Which quantity to draw.</param>
/// <param name="fromMs">Start of the range in milliseconds (UTC), included.</param>
/// <param name="toMs">End of the range in milliseconds (UTC), included.</param>
/// <param name="maxPoints">The point budget; at least 2.</param>
/// <Exceptions>
/// RangeError when maxPoints is below 2.
/// </Exceptions>
export function decimate(
  buffer: SampleBuffer,
  quantity: Quantity,
  fromMs: number,
  toMs: number,
  maxPoints: number,
): DisplayPoint[] {
  if (maxPoints < 2) {
    throw new RangeError('The point budget must be at least 2.');
  }
  const first = buffer.lowerBound(fromMs);
  const end = buffer.lowerBound(toMs + 1);
  const count = end - first;
  if (count <= 0) {
    return [];
  }

  const wanted: number[] = [];
  if (count <= maxPoints) {
    for (let i = first; i < end; i++) {
      wanted.push(i);
    }
  } else {
    const buckets = Math.max(1, Math.floor(maxPoints / 2));
    for (let b = 0; b < buckets; b++) {
      const from = first + Math.floor((b * count) / buckets);
      const to = first + Math.floor(((b + 1) * count) / buckets);
      pickFromBucket(buffer, quantity, from, to, wanted);
    }
  }

  const span = buffer.timeAt(end - 1) - buffer.timeAt(first);
  const gapMs = Math.max(minimumGapMs, (3 * span) / Math.max(1, Math.floor(maxPoints / 2)));
  const points: DisplayPoint[] = [];
  for (const index of wanted) {
    const time = buffer.timeAt(index);
    const previous = points.length > 0 ? points[points.length - 1] : null;
    if (previous !== null && time - previous.time > gapMs) {
      points.push({ time: previous.time + 1, value: Number.NaN, ok: true });
    }
    points.push({ time, value: buffer.valueAt(index, quantity), ok: buffer.okAt(index, quantity) });
  }
  return points;
}

/// <summary>
/// Adds the readings of one bucket that must be drawn: the lowest, the highest and the first one out of range.
/// </summary>
/// <returns>Nothing. The chosen indexes are appended to wanted in time order.</returns>
/// <param name="buffer">The live readings.</param>
/// <param name="quantity">Which quantity.</param>
/// <param name="from">Index of the first reading of the bucket.</param>
/// <param name="to">Index after the last reading of the bucket.</param>
/// <param name="wanted">The list that receives the chosen indexes.</param>
/// <Exceptions>None.</Exceptions>
function pickFromBucket(buffer: SampleBuffer, quantity: Quantity, from: number, to: number, wanted: number[]): void {
  if (to <= from) {
    return;
  }
  let lowest = from;
  let highest = from;
  let firstBad = -1;
  for (let i = from; i < to; i++) {
    const value = buffer.valueAt(i, quantity);
    if (value < buffer.valueAt(lowest, quantity)) {
      lowest = i;
    }
    if (value > buffer.valueAt(highest, quantity)) {
      highest = i;
    }
    if (firstBad < 0 && !buffer.okAt(i, quantity)) {
      firstBad = i;
    }
  }
  const chosen = new Set<number>([lowest, highest]);
  if (firstBad >= 0) {
    chosen.add(firstBad);
  }
  for (const index of [...chosen].sort((a, b) => a - b)) {
    wanted.push(index);
  }
}
