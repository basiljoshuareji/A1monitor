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
/// Computes the visible time span after a zoom that stays live: only the length of the span
/// changes, the right edge stays at "now" (the caller builds the range from the clock).
/// </summary>
/// <returns>The new span in milliseconds, or null when it reaches the whole live window, which
/// means the graph shows the plain live window again.</returns>
/// <param name="spanMs">The span that is shown now, in milliseconds.</param>
/// <param name="factor">Below 1 zooms in (0.5 shows half the time), above 1 zooms out.</param>
/// <param name="windowMs">The length of the live window in milliseconds.</param>
/// <param name="minimumSpanMs">The shortest span that is allowed.</param>
/// <Exceptions>
/// RangeError when the factor is not above 0.
/// </Exceptions>
export function liveSpan(spanMs: number, factor: number, windowMs: number, minimumSpanMs: number): number | null {
  if (!(factor > 0)) {
    throw new RangeError('The zoom factor must be above 0.');
  }
  const span = Math.max(minimumSpanMs, spanMs * factor);
  return span >= windowMs ? null : span;
}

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
/// Tells whether the mouse is at the right edge of a graph, where the newest data is. The zone is
/// the last part of the plot width and the margin to the right of the plot. The wheel stays live
/// there; anywhere else in the graph it zooms around the time under the cursor.
/// </summary>
/// <returns>True when the position is in the right edge zone.</returns>
/// <param name="xPx">The mouse position from the left side of the graph box, in pixels.</param>
/// <param name="widthPx">The width of the graph box in pixels.</param>
/// <param name="plotLeftPx">The margin left of the plot (the axis labels), in pixels.</param>
/// <param name="plotRightMarginPx">The margin right of the plot, in pixels.</param>
/// <param name="fraction">The part of the plot width, counted from its right end, that is the zone (0.1 is a tenth).</param>
/// <Exceptions>None.</Exceptions>
export function inRightEdgeZone(xPx: number, widthPx: number, plotLeftPx: number, plotRightMarginPx: number, fraction: number): boolean {
  const plotWidth = Math.max(0, widthPx - plotLeftPx - plotRightMarginPx);
  return xPx >= plotLeftPx + plotWidth * (1 - fraction);
}

/// <summary>
/// Finds the time under the mouse in a graph. A position over the axis labels or the margins
/// counts as the nearest edge of the plot.
/// </summary>
/// <returns>The time in milliseconds since 1970 (UTC).</returns>
/// <param name="xPx">The mouse position from the left side of the graph box, in pixels.</param>
/// <param name="widthPx">The width of the graph box in pixels.</param>
/// <param name="plotLeftPx">The margin left of the plot (the axis labels), in pixels.</param>
/// <param name="plotRightMarginPx">The margin right of the plot, in pixels.</param>
/// <param name="view">The time range that the plot shows.</param>
/// <Exceptions>None.</Exceptions>
export function timeAtPixel(xPx: number, widthPx: number, plotLeftPx: number, plotRightMarginPx: number, view: ViewRange): number {
  const plotWidth = widthPx - plotLeftPx - plotRightMarginPx;
  const fraction = plotWidth > 0 ? Math.min(1, Math.max(0, (xPx - plotLeftPx) / plotWidth)) : 1;
  return view.from + fraction * (view.to - view.from);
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
