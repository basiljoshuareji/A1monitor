import { Directive, OnDestroy, computed, effect, inject, signal, untracked } from '@angular/core';
import { constantLimits, limitSteps, toDisplayPoints } from '../../core/archive-points';
import { clampToBounds, isWholeRange } from '../../core/archive-range';
import { ApiError, ApiService } from '../../core/api.service';
import { LiveDataService } from '../../core/live-data.service';
import { ArchiveResult, Quantity } from '../../core/models';
import { ViewRange, zoomAround } from '../../core/zoom';
import { ZoomRequest } from '../live-graphs/monitor-chart.component';
import { ArchiveStateService } from './archive-state.service';

/** The point budget of one archive query; the backend reduces the range to about this many points. */
const pointBudget = 2000;

/** The shortest time range that can be zoomed to, in milliseconds. */
const minimumSpanMs = 5000;

/** How long to wait after the last zoom or drag before the data is asked for again, in milliseconds. */
const reloadDelayMs = 200;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The shared base of the temperature and the pressure graph cards of the Archive tab
/// (FR-DAT-03, FR-DAT-04, FR-DAT-06, FR-GRF-06).
/// </summary>
/// <remarks>
/// The archive twin of TimeGraphBase. A card shows a title, its own + and minus buttons and one
/// time graph. The zoom state of this graph alone lives here (the buttons, the mouse wheel and
/// dragging only change the graph they belong to), so one graph can show a short part of the chosen
/// range while the other shows all of it. The buttons zoom around the centre of the view, the wheel
/// around the time under the cursor, and dragging moves the view; the view never leaves the range
/// that the user chose. Every change of the view asks the backend, after a short pause, for the
/// data of the visible part with the same point budget, so a shorter range shows finer detail.
/// A new chosen range puts the view back to the whole range. A change of the limit choice, or (with
/// the current limits) a change of the saved limits, asks again for the same view, because the
/// backend decides every colour. The two dashed limit lines are straight when the limits never changed
/// in the view, and follow the stored limits as steps when they did. This base never compares a value with a limit. A subclass only
/// names its quantity, title and unit; the template is the shared archive-graph-card.html.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Directive()
export abstract class ArchiveGraphBase implements OnDestroy {
  protected readonly state = inject(ArchiveStateService);
  private readonly api = inject(ApiService);
  private readonly live = inject(LiveDataService);

  /** Which quantity this card draws. */
  protected abstract readonly quantity: Quantity;
  /** The title at the top left of the card. */
  protected abstract readonly title: string;
  /** The unit of the quantity, shown on the axis and in the tooltip. */
  protected abstract readonly unit: string;

  /** The part of the chosen range that this graph shows now. */
  protected readonly view = signal<ViewRange | null>(null);
  /** The last answer of the backend for this graph. */
  protected readonly result = signal<ArchiveResult | null>(null);
  /** True while this graph waits for an answer. */
  protected readonly loading = signal(false);

  /** True while this graph shows a part of the chosen range. */
  protected readonly zoomed = computed(() => {
    const bounds = this.state.bounds();
    const view = this.view();
    return bounds !== null && view !== null && !isWholeRange(view, bounds);
  });

  /** The points to draw. */
  protected readonly points = computed(() => toDisplayPoints(this.result()?.points ?? [], this.quantity));
  /** The limits for the two straight dashed lines, or null when the limits changed inside the view. */
  protected readonly limits = computed(() => constantLimits(this.result()?.points ?? [], this.quantity));
  /** The limits as dashed steps, used only when they changed inside the view (otherwise null). */
  protected readonly limitSteps = computed(() => (this.limits() === null ? limitSteps(this.result()?.points ?? [], this.quantity) : null));

  /** The one message under the title: only an empty view says something. */
  protected readonly emptyNote = computed(() => (this.result()?.sampleCount === 0 ? 'There are no stored readings in this view.' : ''));

  private lastBounds: ViewRange | null = null;
  private requestNumber = 0;
  private reloadTimer: ReturnType<typeof setTimeout> | null = null;

  /// <summary>
  /// Creates the card. Whenever the chosen range, the limit choice or (with the current limits) the
  /// saved limits change, the graph asks for its data.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  constructor() {
    effect(() => {
      const bounds = this.state.bounds();
      const thresholds = this.state.thresholds();
      if (thresholds === 'current') {
        // Applying new limits changes the settings, and the colours must follow.
        this.live.settings();
      }
      untracked(() => {
        if (bounds === null) {
          return;
        }
        if (bounds !== this.lastBounds) {
          this.lastBounds = bounds;
          this.view.set(bounds);
        }
        void this.load();
      });
    });
  }

  /// <summary>
  /// Stops a waiting reload and ignores an answer that is still on its way.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  ngOnDestroy(): void {
    this.requestNumber++;
    if (this.reloadTimer !== null) {
      clearTimeout(this.reloadTimer);
    }
  }

  /// <summary>
  /// Adopts the range that the user dragged the graph to.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="range">The range reported by the chart.</param>
  /// <Exceptions>None.</Exceptions>
  protected onView(range: ViewRange): void {
    const bounds = this.state.bounds();
    if (bounds !== null) {
      this.setView(clampToBounds(range, bounds, minimumSpanMs));
    }
  }

  /// <summary>
  /// Zooms for a turn of the mouse wheel, around the time under the cursor. A graph that already
  /// shows the whole range does not zoom out.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="request">The zoom factor and the time under the cursor.</param>
  /// <Exceptions>None.</Exceptions>
  protected onZoomRequest(request: ZoomRequest): void {
    this.zoomBy(request.factor, request.anchorMs);
  }

  /// <summary>
  /// Shows half of the visible time range, around its centre.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  protected zoomIn(): void {
    this.zoomBy(0.5, null);
  }

  /// <summary>
  /// Shows twice the visible time range, around its centre, never more than the chosen range.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  protected zoomOut(): void {
    this.zoomBy(2, null);
  }

  /// <summary>
  /// Zooms the visible range and asks for the data of the new range after a short pause.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="factor">Below 1 zooms in, above 1 zooms out.</param>
  /// <param name="anchorMs">The time that stays in place, or null for the centre of the view.</param>
  /// <Exceptions>None.</Exceptions>
  private zoomBy(factor: number, anchorMs: number | null): void {
    const bounds = this.state.bounds();
    const view = this.view();
    if (bounds === null || view === null || (factor > 1 && !this.zoomed())) {
      return;
    }
    const anchor = anchorMs ?? (view.from + view.to) / 2;
    this.setView(clampToBounds(zoomAround(view, anchor, factor, bounds.to, minimumSpanMs), bounds, minimumSpanMs));
  }

  /// <summary>
  /// Shows a new visible range at once (the graph redraws with the data it has) and asks for the
  /// data of that range after a short pause, so a fast wheel gives one query.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="range">The new visible range.</param>
  /// <Exceptions>None.</Exceptions>
  private setView(range: ViewRange): void {
    this.view.set(range);
    if (this.reloadTimer !== null) {
      clearTimeout(this.reloadTimer);
    }
    this.reloadTimer = setTimeout(() => void this.load(), reloadDelayMs);
  }

  /// <summary>
  /// Asks the backend for the visible range. An old answer that arrives after a newer question is
  /// ignored. A problem is shown in plain words in the Archive panel.
  /// </summary>
  /// <returns>A promise that finishes when the answer arrived.</returns>
  /// <Exceptions>None; an ApiError becomes a message on the screen.</Exceptions>
  private async load(): Promise<void> {
    const view = this.view();
    if (view === null) {
      return;
    }
    if (this.reloadTimer !== null) {
      clearTimeout(this.reloadTimer);
      this.reloadTimer = null;
    }
    const request = ++this.requestNumber;
    this.loading.set(true);
    this.state.serverErrors.set([]);
    try {
      const answer = await this.api.getArchive(new Date(view.from), new Date(view.to), pointBudget, this.state.thresholds());
      if (request === this.requestNumber) {
        this.result.set(answer);
      }
    } catch (error) {
      if (request === this.requestNumber) {
        this.state.serverErrors.set(error instanceof ApiError ? error.errors : ['The stored readings could not be loaded.']);
      }
    } finally {
      if (request === this.requestNumber) {
        this.loading.set(false);
      }
    }
  }
}
