import { DisplayPoint, minimumGapMs } from './decimate';
import { ArchivePoint, Quantity } from './models';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Turns the points of an archive answer into points for the time graph, and finds the limits to
/// draw (FR-DAT-03, FR-DAT-04, FR-DAT-06).
/// </summary>
/// <remarks>
/// The backend has already reduced the range to a point budget and decided the colour of every
/// point (the in-range flags), so nothing here compares a value with a limit. A point that stands
/// for one reading becomes one display point. A point that stands for a bucket of readings becomes
/// two display points, its lowest and its highest value, one millisecond apart, so a short spike
/// stays visible, like in the live graphs. A gap in the data (the backend skips empty buckets)
/// becomes a break in the line. Pure logic, no browser calls.
/// </remarks>
//////////////////////////////////////////////////////////////////////////

/** The limits that apply to the whole drawn range. */
export interface ConstantLimits {
  low: number;
  high: number;
}

/** The limits from this time on, until the next step (the limits of the time of storing can change). */
export interface LimitStep {
  /** The time of the first reading with these limits, in milliseconds since 1970. */
  time: number;
  low: number;
  high: number;
}

/// <summary>
/// Converts the archive points of one quantity into display points.
/// </summary>
/// <returns>Points in time order, with a NaN point wherever the line must break.</returns>
/// <param name="points">The points of the archive answer, in time order.</param>
/// <param name="quantity">Which quantity to draw.</param>
/// <Exceptions>None.</Exceptions>
export function toDisplayPoints(points: readonly ArchivePoint[], quantity: Quantity): DisplayPoint[] {
  if (points.length === 0) {
    return [];
  }
  const first = Date.parse(points[0].timestampUtc);
  const last = Date.parse(points[points.length - 1].timestampUtc);
  const gapMs = Math.max(minimumGapMs, (3 * (last - first)) / Math.max(1, points.length));

  const result: DisplayPoint[] = [];
  for (const point of points) {
    const time = Date.parse(point.timestampUtc);
    const ok = quantity === 'temperature' ? point.temperatureInRange : point.pressureInRange;
    const low = quantity === 'temperature' ? point.temperatureMin : point.pressureMin;
    const average = quantity === 'temperature' ? point.temperatureAvg : point.pressureAvg;
    const high = quantity === 'temperature' ? point.temperatureMax : point.pressureMax;

    const previous = result.length > 0 ? result[result.length - 1] : null;
    if (previous !== null && time - previous.time > gapMs) {
      result.push({ time: previous.time + 1, value: Number.NaN, ok: true });
    }
    if (point.count <= 1) {
      result.push({ time, value: average, ok });
    } else {
      result.push({ time, value: low, ok });
      result.push({ time: time + 1, value: high, ok });
    }
  }
  return result;
}

/// <summary>
/// Finds the limits to draw as the two dashed lines, when one pair of limits applies to the whole
/// range. With the limits of the time of storing, the limits can change inside a range (the user
/// changed them), and one pair of lines would then be wrong.
/// </summary>
/// <returns>The limits, or null when there are no points or the limits changed inside the range.</returns>
/// <param name="points">The points of the archive answer.</param>
/// <param name="quantity">Which quantity.</param>
/// <Exceptions>None.</Exceptions>
export function constantLimits(points: readonly ArchivePoint[], quantity: Quantity): ConstantLimits | null {
  if (points.length === 0) {
    return null;
  }
  const low = quantity === 'temperature' ? points[0].tempLow : points[0].presLow;
  const high = quantity === 'temperature' ? points[0].tempHigh : points[0].presHigh;
  for (const point of points) {
    const pointLow = quantity === 'temperature' ? point.tempLow : point.presLow;
    const pointHigh = quantity === 'temperature' ? point.tempHigh : point.presHigh;
    if (pointLow !== low || pointHigh !== high) {
      return null;
    }
  }
  return { low, high };
}

/// <summary>
/// Lists the limits of the time of storing as steps, for the two dashed lines when the limits
/// changed inside the range. Only the readings where a limit differs from the one before are kept.
/// </summary>
/// <returns>The steps in time order; empty when there are no points.</returns>
/// <param name="points">The points of the archive answer, in time order.</param>
/// <param name="quantity">Which quantity.</param>
/// <Exceptions>None.</Exceptions>
export function limitSteps(points: readonly ArchivePoint[], quantity: Quantity): LimitStep[] {
  const steps: LimitStep[] = [];
  for (const point of points) {
    const low = quantity === 'temperature' ? point.tempLow : point.presLow;
    const high = quantity === 'temperature' ? point.tempHigh : point.presHigh;
    const previous = steps.length > 0 ? steps[steps.length - 1] : null;
    if (previous === null || previous.low !== low || previous.high !== high) {
      steps.push({ time: Date.parse(point.timestampUtc), low, high });
    }
  }
  return steps;
}
