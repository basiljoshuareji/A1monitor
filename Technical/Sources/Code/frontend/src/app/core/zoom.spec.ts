import { clampRange, followToleranceMs, inRightEdgeZone, liveSpan, timeAtPixel, zoomAround, zoomedRange } from './zoom';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for zooming the time axis (FR-GRF-06). The important case: zooming into the live window
/// stays at the newest data, not at the middle of the window.
/// </summary>
//////////////////////////////////////////////////////////////////////////
describe('zoom', () => {
  const now = Date.UTC(2026, 11, 2, 12, 0, 0);
  const hour = 3_600_000;
  const minimum = 5000;

  it('zooms into the live window around its right edge, where the newest data is', () => {
    const live = { from: now - hour, to: now };

    const zoomed = zoomedRange(live, now, 0.5, minimum);

    expect(zoomed.to).toBe(now);
    expect(zoomed.to - zoomed.from).toBe(hour / 2);
  });

  it('keeps following the newest reading when zooming in repeatedly', () => {
    let view = { from: now - hour, to: now };
    for (let i = 0; i < 12; i++) {
      view = zoomedRange(view, now, 0.5, minimum);
    }

    expect(view.to).toBe(now);
    expect(view.to - view.from).toBe(minimum);
  });

  it('zooms around the centre when the view was moved into the past', () => {
    const past = { from: now - 2 * hour, to: now - hour };

    const zoomed = zoomedRange(past, now, 0.5, minimum);

    expect(zoomed.from).toBe(now - 1.75 * hour);
    expect(zoomed.to).toBe(now - 1.25 * hour);
  });

  it('counts a view that ends a moment before now as following the newest reading', () => {
    const view = { from: now - 60_000, to: now - followToleranceMs + 1 };

    expect(zoomedRange(view, now, 0.5, minimum).to).toBe(view.to);
  });

  it('zooms out to twice the range, anchored at the right edge while following', () => {
    const view = { from: now - 600_000, to: now };

    const zoomed = zoomedRange(view, now, 2, minimum);

    expect(zoomed).toEqual({ from: now - 1_200_000, to: now });
  });

  it('never ends in the future', () => {
    const view = { from: now - 30_000, to: now + 10_000 };

    const zoomed = zoomedRange(view, now, 1, minimum);

    expect(zoomed.to).toBe(now);
    expect(zoomed.to - zoomed.from).toBe(40_000);
  });

  it('never gets shorter than the minimum span', () => {
    expect(clampRange({ from: now - 100, to: now }, now, minimum)).toEqual({ from: now - minimum, to: now });
    expect(zoomedRange({ from: now - 6000, to: now }, now, 0.1, minimum).to - zoomedRange({ from: now - 6000, to: now }, now, 0.1, minimum).from).toBe(minimum);
  });

  it('refuses a factor that is not above zero', () => {
    expect(() => zoomedRange({ from: 0, to: 1000 }, 1000, 0, minimum)).toThrow(RangeError);
    expect(() => zoomedRange({ from: 0, to: 1000 }, 1000, -1, minimum)).toThrow(RangeError);
  });

  // liveSpan: zooming that stays live changes only the length of the span.
  it('halves the live span when zooming in and keeps it above the minimum', () => {
    expect(liveSpan(hour, 0.5, hour, minimum)).toBe(hour / 2);
    expect(liveSpan(6000, 0.01, hour, minimum)).toBe(minimum);
  });

  it('returns null when a live zoom out reaches the whole window', () => {
    expect(liveSpan(hour / 2, 2, hour, minimum)).toBeNull();
    expect(liveSpan(hour / 4, 2, hour, minimum)).toBe(hour / 2);
  });

  it('undoes a live zoom in with the inverse factor', () => {
    const inward = liveSpan(900_000, 0.8, hour, minimum) as number;

    expect(liveSpan(inward, 1 / 0.8, hour, minimum)).toBeCloseTo(900_000, 6);
  });

  it('refuses a live zoom factor that is not above zero', () => {
    expect(() => liveSpan(1000, 0, hour, minimum)).toThrow(RangeError);
  });

  // inRightEdgeZone: a graph 1000 px wide with 58 px left and 24 px right margins has a 918 px plot,
  // so the last tenth of the plot starts at 58 + 826.2 = 884.2 px.
  it('is not in the right edge zone in the middle of the plot or over the axis labels', () => {
    expect(inRightEdgeZone(500, 1000, 58, 24, 0.1)).toBe(false);
    expect(inRightEdgeZone(10, 1000, 58, 24, 0.1)).toBe(false);
    expect(inRightEdgeZone(884, 1000, 58, 24, 0.1)).toBe(false);
  });

  it('is in the right edge zone in the last tenth of the plot and in the margin right of it', () => {
    expect(inRightEdgeZone(885, 1000, 58, 24, 0.1)).toBe(true);
    expect(inRightEdgeZone(970, 1000, 58, 24, 0.1)).toBe(true);
    expect(inRightEdgeZone(999, 1000, 58, 24, 0.1)).toBe(true);
  });

  it('copes with a box that is narrower than its margins', () => {
    expect(inRightEdgeZone(40, 60, 58, 24, 0.1)).toBe(false);
    expect(inRightEdgeZone(59, 60, 58, 24, 0.1)).toBe(true);
  });

  // timeAtPixel: the time under the mouse, so the wheel can zoom around it.
  it('finds the time under the mouse, and the nearest edge over the margins', () => {
    const view = { from: now - hour, to: now };

    expect(timeAtPixel(58, 1000, 58, 24, view)).toBe(now - hour);
    expect(timeAtPixel(517, 1000, 58, 24, view)).toBe(now - hour / 2);
    expect(timeAtPixel(976, 1000, 58, 24, view)).toBe(now);
    expect(timeAtPixel(10, 1000, 58, 24, view)).toBe(now - hour);
    expect(timeAtPixel(999, 1000, 58, 24, view)).toBe(now);
  });

  // zoomAround: the wheel away from the right edge zooms around the cursor.
  it('keeps the time under the cursor in place when zooming in around it', () => {
    const view = { from: now - hour - 600_000, to: now - 600_000 };
    const anchor = view.from + 0.25 * hour;

    const zoomed = zoomAround(view, anchor, 0.5, now, minimum);

    expect(zoomed.to - zoomed.from).toBe(hour / 2);
    expect((anchor - zoomed.from) / (zoomed.to - zoomed.from)).toBeCloseTo(0.25, 10);
  });

  it('undoes a zoom in with the inverse factor, so wheel up and wheel down are symmetric', () => {
    const view = { from: now - 2 * hour, to: now - hour };
    const anchor = view.from + 0.4 * hour;

    const back = zoomAround(zoomAround(view, anchor, 0.8, now, minimum), anchor, 1 / 0.8, now, minimum);

    expect(back.from).toBeCloseTo(view.from, 3);
    expect(back.to).toBeCloseTo(view.to, 3);
  });

  it('does not let a zoom out end in the future and never gets shorter than the minimum span', () => {
    const live = { from: now - 600_000, to: now };

    expect(zoomAround(live, now - 300_000, 2, now, minimum)).toEqual({ from: now - 1_200_000, to: now });
    const tiny = zoomAround({ from: now - 6000, to: now }, now - 3000, 0.01, now, minimum);
    expect(tiny.to - tiny.from).toBe(minimum);
  });

  it('refuses a zoom factor that is not above zero when zooming around a point', () => {
    expect(() => zoomAround({ from: 0, to: 1000 }, 500, 0, 1000, minimum)).toThrow(RangeError);
  });
});
