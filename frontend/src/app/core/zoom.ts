//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The arithmetic of zooming the time axis of the live graphs in and out (FR-GRF-06).
/// </summary>
/// <remarks>
/// While the view reaches "now" (the live window, or a zoomed view that still ends at the newest
/// reading) zooming stays anchored to its right edge, because that is where the data is: zooming
/// around the middle of a one hour window would look at data from half an hour ago. A view that
/// was moved into the past zooms around its own centre. The result never ends in the future and
/// is never shorter than the minimum span. Pure logic, no browser calls.
/// </remarks>
//////////////////////////////////////////////////////////////////////////

/** A time range in milliseconds since 1970 (UTC). */
export interface ViewRange {
  from: number;
  to: number;
}

/** How close to "now" a view must end, in milliseconds, to count as following the newest reading. */
export const followToleranceMs = 3000;

/// <summary>
/// Computes the range after zooming.
/// </summary>
/// <returns>The new range.</returns>
/// <param name="view">The range that is shown now.</param>
/// <param name="nowMs">The current time in milliseconds.</param>
/// <param name="factor">Below 1 zooms in (0.5 shows half the time), above 1 zooms out.</param>
/// <param name="minimumSpanMs">The shortest range that is allowed.</param>
/// <Exceptions>
/// RangeError when the factor is not above 0.
/// </Exceptions>
export function zoomedRange(view: ViewRange, nowMs: number, factor: number, minimumSpanMs: number): ViewRange {
  if (!(factor > 0)) {
    throw new RangeError('The zoom factor must be above 0.');
  }
  const span = Math.max(minimumSpanMs, (view.to - view.from) * factor);
  const followsNow = view.to >= nowMs - followToleranceMs;
  return clampRange(followsNow ? { from: view.to - span, to: view.to } : centred(view, span), nowMs, minimumSpanMs);
}

/// <summary>
/// Computes the range after zooming around a point in time, for example the mouse cursor. The
/// point keeps its relative position in the view, so it stays under the cursor.
/// </summary>
/// <returns>The new range.</returns>
/// <param name="view">The range that is shown now.</param>
/// <param name="anchorMs">The time that stays in place, in milliseconds.</param>
/// <param name="factor">Below 1 zooms in, above 1 zooms out. A factor and its inverse undo each other.</param>
/// <param name="nowMs">The current time in milliseconds.</param>
/// <param name="minimumSpanMs">The shortest range that is allowed.</param>
/// <Exceptions>
/// RangeError when the factor is not above 0.
/// </Exceptions>
export function zoomAround(view: ViewRange, anchorMs: number, factor: number, nowMs: number, minimumSpanMs: number): ViewRange {
  if (!(factor > 0)) {
    throw new RangeError('The zoom factor must be above 0.');
  }
  const oldSpan = view.to - view.from;
  const span = Math.max(minimumSpanMs, oldSpan * factor);
  const fraction = oldSpan > 0 ? Math.min(1, Math.max(0, (anchorMs - view.from) / oldSpan)) : 0.5;
  const from = anchorMs - fraction * span;
  return clampRange({ from, to: from + span }, nowMs, minimumSpanMs);
}

/// <summary>
/// Keeps a range inside the allowed limits: not in the future and not shorter than the minimum.
/// </summary>
/// <returns>The adjusted range.</returns>
/// <param name="view">The wanted range.</param>
/// <param name="nowMs">The current time in milliseconds.</param>
/// <param name="minimumSpanMs">The shortest range that is allowed.</param>
/// <Exceptions>None.</Exceptions>
export function clampRange(view: ViewRange, nowMs: number, minimumSpanMs: number): ViewRange {
  let { from, to } = view;
  if (to > nowMs) {
    from -= to - nowMs;
    to = nowMs;
  }
  if (to - from < minimumSpanMs) {
    from = to - minimumSpanMs;
  }
  return { from, to };
}

/// <summary>
/// Makes a range of the given length around the centre of another range.
/// </summary>
/// <returns>The centred range.</returns>
/// <param name="view">The range whose centre is kept.</param>
/// <param name="span">The length of the new range in milliseconds.</param>
/// <Exceptions>None.</Exceptions>
function centred(view: ViewRange, span: number): ViewRange {
  const centre = (view.from + view.to) / 2;
  return { from: centre - span / 2, to: centre + span / 2 };
}
