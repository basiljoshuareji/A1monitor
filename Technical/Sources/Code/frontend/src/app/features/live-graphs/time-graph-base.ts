import { Directive, computed, inject, input, output } from '@angular/core';
import { decimate } from '../../core/decimate';
import { LiveDataService } from '../../core/live-data.service';
import { ViewRange } from '../../core/zoom';
import { ZoomRequest } from './monitor-chart.component';

/** The most points that one graph draws; zooming in reduces the same range with the same budget. */
const pointBudget = 1500;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The shared base of the temperature and the pressure graph cards (FR-GRF-01, FR-GRF-02).
/// </summary>
/// <remarks>
/// A card shows a title and one time graph. The base holds everything the two cards have in
/// common: the time range input, the events for panning and wheel zoom, the reduced points of the
/// quantity (read from the sample buffer in LiveDataService) and the two limits from the saved
/// settings. A subclass only names its quantity, title and unit. The card's template and styles
/// are shared files (time-graph-card.html and time-graph-card.css). The base never compares a
/// value with a limit: the colours come from the flags that the backend decided.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Directive()
export abstract class TimeGraphBase {
  protected readonly live = inject(LiveDataService);

  /** The time range to show, in milliseconds since 1970 (UTC). */
  readonly range = input.required<ViewRange>();
  /** The range after the user dragged the graph. */
  readonly viewChange = output<ViewRange>();
  /** A wheel turn over the graph: the time under the cursor and the zoom factor. */
  readonly zoomRequest = output<ZoomRequest>();

  /** Which quantity of the sample buffer this card draws. */
  protected abstract readonly quantity: 'temperature' | 'pressure';
  /** The title at the top left of the card. */
  protected abstract readonly title: string;
  /** The unit of the quantity, shown on the axis and in the tooltip. */
  protected abstract readonly unit: string;

  /** The reduced points for the time range; redrawn whenever a reading arrives or the range changes. */
  protected readonly points = computed(() => {
    this.live.bufferVersion();
    const { from, to } = this.range();
    return decimate(this.live.buffer, this.quantity, from, to, pointBudget);
  });

  /** The low limit of the quantity, or null before the settings are loaded. */
  protected readonly low = computed(() => this.live.settings()?.[this.quantity]?.low ?? null);
  /** The high limit of the quantity, or null before the settings are loaded. */
  protected readonly high = computed(() => this.live.settings()?.[this.quantity]?.high ?? null);
}
