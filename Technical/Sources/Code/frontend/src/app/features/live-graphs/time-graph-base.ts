import { Directive, computed, inject, signal } from '@angular/core';
import { decimate, gapForRate } from '../../core/decimate';
import { LiveDataService } from '../../core/live-data.service';
import { modeAreas } from '../../core/mode-areas';
import { windowLabel } from '../../core/window-label';
import { ViewRange, clampRange, followToleranceMs, liveSpan, zoomAround, zoomedRange } from '../../core/zoom';
import { ZoomRequest } from './monitor-chart.component';

/** The shortest time range that can be zoomed to, in milliseconds. */
const minimumSpanMs = 5000;

/** The most points that one graph draws; zooming in reduces the same range with the same budget. */
const pointBudget = 1500;

/** The zoom of one graph: live (the right edge follows the clock) or frozen on a past range. */
type ZoomState = { windowMinutes: number } & ({ kind: 'live'; spanMs: number } | { kind: 'frozen'; view: ViewRange });

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The shared base of the temperature and the pressure graph cards (FR-GRF-01, FR-GRF-02,
/// FR-GRF-05, FR-GRF-06).
/// </summary>
/// <remarks>
/// A card shows a title, its own "Show the last" window choice, its own zoom buttons and one time graph. The base holds everything the
/// two cards have in common: the zoom state of this graph alone (the buttons, the mouse wheel and
/// dragging only change the graph they belong to), the time range that follows from it, the
/// reduced points of the quantity (read from the sample buffer in LiveDataService), the two
/// limits from the saved settings and the times where Simulation mode starts and ends (a vertical line each). Each card has its own window (the last 30 minutes, 1 hour or 3 hours),
/// saved in the settings, so the two graphs can show different windows. Without zoom a card shows its
/// window and slides along with the clock. The buttons, and the wheel with the cursor at the right edge, zoom live:
/// only the length of the visible span changes, the right edge stays at "now" and keeps sliding,
/// so the newest readings stay in view. The wheel with the cursor anywhere else in the graph
/// zooms around the time under the cursor and freezes on that part of the history. Zooming out
/// to the whole window is the plain live view again. Dragging the graph into the past freezes
/// it on a fixed range (the buttons then zoom that range); dragging back to the right edge makes
/// it live again, and "Back to live" returns at once. Every zoom draws the range again from the
/// buffer with the same point budget, so finer detail appears. Choosing another window on a card puts
/// that graph back to live (the other graph is not touched). A subclass only names its quantity, title and
/// unit. The card's template and styles are shared files (time-graph-card.html and
/// time-graph-card.css). The base never compares a value with a limit: the colours come from the
/// flags that the backend decided.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Directive()
export abstract class TimeGraphBase {
  protected readonly live = inject(LiveDataService);

  /** Which quantity of the sample buffer this card draws. */
  protected abstract readonly quantity: 'temperature' | 'pressure';
  /** The title at the top left of the card. */
  protected abstract readonly title: string;
  /** The unit of the quantity, shown on the axis and in the tooltip. */
  protected abstract readonly unit: string;

  /** The zoom of this graph and the window it was made for, or null while the graph shows the live window. */
  private readonly zoom = signal<ZoomState | null>(null);

  /** The window of the live view of this graph in minutes, chosen in the card's "Show the last" drop-down. */
  protected readonly windowMinutes = computed(() => {
    const display = this.live.settings()?.display;
    return (this.quantity === 'temperature' ? display?.temperatureWindowMinutes : display?.pressureWindowMinutes) ?? 60;
  });
  /** The windows that can be chosen, in minutes (from the backend). */
  protected readonly windowOptions = computed(() => this.live.limits()?.graphWindowMinutes ?? [30, 60, 180]);
  /** The zoom that counts now; a zoom made for another window no longer counts. */
  private readonly activeZoom = computed(() => {
    const zoom = this.zoom();
    return zoom !== null && zoom.windowMinutes === this.windowMinutes() ? zoom : null;
  });
  /** True while this graph shows a zoomed or moved range instead of the whole live window. */
  protected readonly zoomed = computed(() => this.activeZoom() !== null);

  /** The time range that this graph shows now; a live range is built from the clock, so it slides. */
  protected readonly range = computed<ViewRange>(() => {
    const zoom = this.activeZoom();
    if (zoom !== null && zoom.kind === 'frozen') {
      return zoom.view;
    }
    const now = this.live.now();
    const span = zoom === null ? this.windowMinutes() * 60_000 : zoom.spanMs;
    return { from: now - span, to: now };
  });

  /** The reduced points for the time range; redrawn whenever a reading arrives or the range changes. */
  protected readonly points = computed(() => {
    this.live.bufferVersion();
    const { from, to } = this.range();
    return decimate(this.live.buffer, this.quantity, from, to, pointBudget, gapForRate(this.live.settings()?.acquisitionRateSeconds ?? 1));
  });

  /** The time ranges of the simulation inside the range; the chart shades each with a slightly darker area. */
  protected readonly modeAreas = computed(() => {
    this.live.bufferVersion();
    const { from, to } = this.range();
    return modeAreas(this.live.buffer, from, to);
  });

  /** The low limit of the quantity, or null before the settings are loaded. */
  protected readonly low = computed(() => this.live.settings()?.[this.quantity]?.low ?? null);
  /** The high limit of the quantity, or null before the settings are loaded. */
  protected readonly high = computed(() => this.live.settings()?.[this.quantity]?.high ?? null);

  /// <summary>
  /// Writes a window length for the drop-down.
  /// </summary>
  /// <returns>For example "30 minutes", "1 hour" or "3 hours".</returns>
  /// <param name="minutes">The window in minutes.</param>
  /// <Exceptions>None.</Exceptions>
  protected windowLabel(minutes: number): string {
    return windowLabel(minutes);
  }

  /// <summary>
  /// Saves the window that the user chose for this graph. A refusal is shown as a notice.
  /// </summary>
  /// <returns>A promise that finishes when the window is saved.</returns>
  /// <param name="event">The change event of the drop-down.</param>
  /// <Exceptions>None; a failure is shown as a notice.</Exceptions>
  protected async changeWindow(event: Event): Promise<void> {
    const result = await this.live.applyGraphWindow(this.quantity, Number((event.target as HTMLSelectElement).value));
    if (!result.ok) {
      this.live.addNotice('Warning', result.errors.join(' '));
    }
  }

  /// <summary>
  /// Adopts the range that the user panned to with the mouse.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="view">The range reported by the chart.</param>
  /// <Exceptions>None.</Exceptions>
  protected onView(view: ViewRange): void {
    this.adopt(clampRange(view, this.live.now(), minimumSpanMs));
  }

  /// <summary>
  /// Zooms for a turn of the mouse wheel, which counts anywhere in the graph. With the cursor at
  /// the right edge the graph stays live (the span changes, the right edge keeps following the
  /// clock). With the cursor anywhere else the graph zooms around the time under the cursor and
  /// freezes on that part of the history (a view that reaches the present is live again).
  /// Zooming out stops at the live window.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="request">The zoom factor of the wheel turn, the time under the cursor and whether the cursor is at the right edge.</param>
  /// <Exceptions>None.</Exceptions>
  protected onZoomRequest(request: ZoomRequest): void {
    if (this.activeZoom() === null && request.factor > 1) {
      return;
    }
    if (request.atRightEdge) {
      this.zoomLive(request.factor);
      return;
    }
    this.adopt(zoomAround(this.range(), request.anchorMs, request.factor, this.live.now(), minimumSpanMs));
  }

  /// <summary>
  /// Shows half of the current time range. A live graph stays live; a graph that was panned into
  /// the past zooms around the centre of its view.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  protected zoomIn(): void {
    this.zoomByButton(0.5);
  }

  /// <summary>
  /// Shows twice the current time range, or returns to the live window when that covers it all.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  protected zoomOut(): void {
    this.zoomByButton(2);
  }

  /// <summary>
  /// Returns this graph to the live window that follows the clock.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  protected backToLive(): void {
    this.zoom.set(null);
  }

  /// <summary>
  /// Zooms for a button press: live graphs change the span, frozen graphs zoom their range.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="factor">Below 1 zooms in, above 1 zooms out.</param>
  /// <Exceptions>None.</Exceptions>
  private zoomByButton(factor: number): void {
    const zoom = this.activeZoom();
    if (zoom !== null && zoom.kind === 'frozen') {
      this.adopt(zoomedRange(this.range(), this.live.now(), factor, minimumSpanMs));
    } else {
      this.zoomLive(factor);
    }
  }

  /// <summary>
  /// Changes the span of a live graph; the right edge stays at "now". Reaching the whole window
  /// shows the plain live window again.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="factor">Below 1 zooms in, above 1 zooms out.</param>
  /// <Exceptions>None.</Exceptions>
  private zoomLive(factor: number): void {
    const range = this.range();
    this.setLive(liveSpan(range.to - range.from, factor, this.windowMinutes() * 60_000, minimumSpanMs));
  }

  /// <summary>
  /// Takes a wanted range: one that ends at the present (within the follow tolerance) becomes a
  /// live zoom of that length, any other range freezes the graph on it.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="view">The wanted range.</param>
  /// <Exceptions>None.</Exceptions>
  private adopt(view: ViewRange): void {
    const span = view.to - view.from;
    if (span >= this.windowMinutes() * 60_000) {
      this.zoom.set(null);
    } else if (view.to >= this.live.now() - followToleranceMs) {
      this.setLive(span);
    } else {
      this.zoom.set({ kind: 'frozen', view, windowMinutes: this.windowMinutes() });
    }
  }

  /// <summary>
  /// Sets a live zoom.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="spanMs">The visible span in milliseconds, or null for the whole live window.</param>
  /// <Exceptions>None.</Exceptions>
  private setLive(spanMs: number | null): void {
    this.zoom.set(spanMs === null ? null : { kind: 'live', spanMs, windowMinutes: this.windowMinutes() });
  }
}
