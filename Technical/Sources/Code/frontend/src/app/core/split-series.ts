import { DisplayPoint } from './decimate';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Splits the points of a graph into a green series and a red series, using the in-range flag
/// that the backend decided on each point (FR-GRF-04).
/// </summary>
/// <remarks>
/// The charting library cannot colour a line by a flag, so the line is drawn as two series. A
/// line segment takes the colour of the flag of its end point, and both of its end points are put
/// into that series so the coloured parts join up without gaps. A break (a NaN value) is null in
/// both series, so the line really breaks there. A value is never compared with a limit here.
/// Pure logic, no browser calls.
/// </remarks>
//////////////////////////////////////////////////////////////////////////

/** One entry of a series: [time in milliseconds, value or null, flag 1 = in range, 0 = out of range]. */
export type SeriesEntry = [number, number | null, number];

/** The data of the two series. */
export interface SplitSeries {
  inRange: SeriesEntry[];
  outOfRange: SeriesEntry[];
}

/// <summary>
/// Splits the points into the in-range series and the out-of-range series.
/// </summary>
/// <returns>Both series with one entry per point; the entries that a series does not use hold null.</returns>
/// <param name="points">The points to draw, in time order.</param>
/// <Exceptions>None.</Exceptions>
export function splitByFlag(points: DisplayPoint[]): SplitSeries {
  const inRange: SeriesEntry[] = points.map((p) => [p.time, null, 1]);
  const outOfRange: SeriesEntry[] = points.map((p) => [p.time, null, 0]);
  for (let i = 1; i < points.length; i++) {
    const here = points[i];
    const before = points[i - 1];
    if (!Number.isFinite(here.value) || !Number.isFinite(before.value)) {
      continue;
    }
    const target = here.ok ? inRange : outOfRange;
    target[i][1] = here.value;
    target[i - 1][1] = before.value;
  }
  return { inRange, outOfRange };
}
