import { SampleBuffer } from './sample-buffer';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Finds the time ranges of the simulation in a time range of the live buffer, so the graphs can
/// shade them with a slightly darker area.
/// </summary>
/// <remarks>
/// The simulation flag of a reading is on from the first reading after the user pressed Set in
/// Simulation mode (not when Simulation mode was only chosen) until the first reading after the
/// user chose Runtime mode. An area starts at the first reading with the flag on and ends at the
/// first reading with the flag off. A range that begins inside a simulation gets an area that
/// starts at the left edge of the range. An area that is still open at the newest reading ends at
/// that reading, so the shade stops where the line stops; when the range ends before the newest
/// reading, the simulation goes on past the range and the area runs to the right edge of the
/// range. The raw readings are checked, never the reduced points, so no zoom level or point
/// budget can hide an area. Pure logic, no browser calls.
/// </remarks>
//////////////////////////////////////////////////////////////////////////

/** One shaded time range, in milliseconds since 1970 (UTC). */
export interface ModeArea {
  from: number;
  to: number;
}

/// <summary>
/// Lists the simulation areas inside a time range.
/// </summary>
/// <returns>The areas in time order; empty when no simulation touches the range.</returns>
/// <param name="buffer">The live readings.</param>
/// <param name="fromMs">Start of the range in milliseconds (UTC), included.</param>
/// <param name="toMs">End of the range in milliseconds (UTC), included.</param>
/// <Exceptions>None.</Exceptions>
export function modeAreas(buffer: SampleBuffer, fromMs: number, toMs: number): ModeArea[] {
  const first = buffer.lowerBound(fromMs);
  const end = buffer.lowerBound(toMs + 1);
  const areas: ModeArea[] = [];
  let start: number | null = null;
  for (let i = first; i < end; i++) {
    const simulation = buffer.simulationAt(i);
    const before = i > 0 && buffer.simulationAt(i - 1);
    if (simulation && start === null) {
      // A reading with the flag on right after one with the flag off starts an area; one right
      // after a reading with the flag on (only at the left edge) means the area began off the graph.
      start = before ? fromMs : buffer.timeAt(i);
    } else if (!simulation && start !== null) {
      areas.push({ from: start, to: buffer.timeAt(i) });
      start = null;
    } else if (!simulation && before && i === first) {
      // The simulation ended at the first reading of the range, so the area is from the left edge to there.
      areas.push({ from: fromMs, to: buffer.timeAt(i) });
    }
  }
  if (start !== null) {
    const continues = end < buffer.count;
    areas.push({ from: start, to: continues ? toMs : buffer.timeAt(end - 1) });
  }
  return areas;
}
