import { clampRange, followToleranceMs, zoomAround, zoomedRange } from './zoom';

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

  // zoomAround: the mouse wheel zooms around the cursor.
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

    const inward = zoomAround(view, anchor, 0.8, now, minimum);
    const back = zoomAround(inward, anchor, 1 / 0.8, now, minimum);

    expect(back.from).toBeCloseTo(view.from, 3);
    expect(back.to).toBeCloseTo(view.to, 3);
  });

  it('does not let a zoom out end in the future', () => {
    const view = { from: now - 600_000, to: now };

    const zoomed = zoomAround(view, now - 300_000, 2, now, minimum);

    expect(zoomed.to).toBe(now);
    expect(zoomed.to - zoomed.from).toBe(1_200_000);
  });

  it('never gets shorter than the minimum span when zooming around a point', () => {
    const view = { from: now - 6000, to: now };

    const zoomed = zoomAround(view, now - 3000, 0.01, now, minimum);

    expect(zoomed.to - zoomed.from).toBe(minimum);
  });

  it('treats an anchor outside the view as the nearest edge', () => {
    const view = { from: now - 100_000, to: now - 50_000 };

    const zoomed = zoomAround(view, now, 0.5, now, minimum);

    expect(zoomed.to).toBe(now);
  });

  it('refuses a zoom factor that is not above zero when zooming around a point', () => {
    expect(() => zoomAround({ from: 0, to: 1000 }, 500, 0, 1000, minimum)).toThrow(RangeError);
  });
});
