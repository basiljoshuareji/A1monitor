import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { LiveDataService } from '../../core/live-data.service';
import { ViewRange, clampRange, zoomAround, zoomedRange } from '../../core/zoom';
import { GraphControlsComponent } from './graph-controls.component';
import { ZoomRequest } from './monitor-chart.component';
import { PressureTimeGraphComponent } from './pressure-time-graph.component';
import { TemperatureTimeGraphComponent } from './temperature-time-graph.component';

/** The shortest time range that can be zoomed to, in milliseconds. */
const minimumSpanMs = 5000;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The live graphs area: the shared controls above the temperature and the pressure graph cards
/// (FR-GRF-02, FR-GRF-03, FR-GRF-05, FR-GRF-06).
/// </summary>
/// <remarks>
/// This component owns the one time range that both graphs show. In live mode the graphs show the
/// last 1, 6 or 12 hours and slide along with the clock. Zooming in (the buttons, the mouse wheel
/// or a drag) freezes the view on a time range and the cards draw it again from the buffer with
/// the same point budget, so finer detail appears. Zooming out, with the minus button or the wheel,
/// widens the range and returns to the live window when the range would reach the whole window.
/// The wheel zooms around the time under the cursor and the buttons zoom around the newest data.
/// The window choice is saved in the settings. The two cards share the height equally and fill the
/// space that the parent gives this component.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-live-graphs',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [GraphControlsComponent, TemperatureTimeGraphComponent, PressureTimeGraphComponent],
  template: `
    <section class="area" aria-label="Live graphs">
      <app-graph-controls
        [windowMinutes]="windowMinutes()"
        [windowOptions]="windowOptions()"
        [zoomed]="zoomed()"
        (windowChange)="changeWindow($event)"
        (zoomIn)="zoomIn()"
        (zoomOut)="zoomOut()"
        (backToLive)="backToLive()"
      />
      @if (empty()) {
        <p class="muted note">No readings yet. Connect to the device to see live values.</p>
      }
      <div class="cards">
        <app-temperature-time-graph [range]="range()" (viewChange)="onView($event)" (zoomRequest)="onZoomRequest($event)" />
        <app-pressure-time-graph [range]="range()" (viewChange)="onView($event)" (zoomRequest)="onZoomRequest($event)" />
      </div>
      <p class="muted note">
        {{ zoomed() ? 'Zoomed view. Time details are redrawn for this range.' : 'Live view. Green means in range, red means out of range; dashed lines are your limits.' }}
      </p>
    </section>
  `,
  styles: `
    :host {
      display: block;
      min-height: 0;
    }
    .area {
      display: flex;
      flex-direction: column;
      gap: 0.5rem;
      height: 100%;
      min-height: 0;
    }
    .cards {
      flex: 1;
      display: grid;
      grid-template-rows: minmax(0, 1fr) minmax(0, 1fr);
      gap: 0.75rem;
      min-height: 0;
    }
    .note {
      margin: 0;
      font-size: 0.85rem;
    }
  `,
})
export class LiveGraphsComponent {
  private readonly live = inject(LiveDataService);

  protected readonly settings = this.live.settings;
  /** The zoomed time range, or null while the graphs follow the clock. */
  private readonly zoom = signal<ViewRange | null>(null);

  protected readonly zoomed = computed(() => this.zoom() !== null);
  protected readonly windowMinutes = computed(() => this.settings()?.display.graphWindowMinutes ?? 60);
  protected readonly windowOptions = computed(() => this.live.limits()?.graphWindowMinutes ?? [60, 360, 720]);
  protected readonly empty = computed(() => {
    this.live.bufferVersion();
    return this.live.buffer.count === 0;
  });

  /** The time range that is shown now. */
  protected readonly range = computed<ViewRange>(() => {
    const zoom = this.zoom();
    if (zoom !== null) {
      return zoom;
    }
    const now = this.live.now();
    return { from: now - this.windowMinutes() * 60_000, to: now };
  });

  /// <summary>
  /// Saves the chosen window and returns to the live view.
  /// </summary>
  /// <returns>A promise that finishes when the window is saved.</returns>
  /// <param name="minutes">The chosen window in minutes.</param>
  /// <Exceptions>None; a failure is shown as a notice.</Exceptions>
  protected async changeWindow(minutes: number): Promise<void> {
    this.zoom.set(null);
    const result = await this.live.applyGraphWindow(minutes);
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
    this.zoom.set(clampRange(view, this.live.now(), minimumSpanMs));
  }

  /// <summary>
  /// Zooms around the time under the mouse cursor. Zooming out stops at the live window: when the
  /// wider range would cover the whole window, the graphs go back to live.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="request">The time under the cursor and the zoom factor of the wheel turn.</param>
  /// <Exceptions>None.</Exceptions>
  protected onZoomRequest(request: ZoomRequest): void {
    if (request.factor > 1 && this.zoom() === null) {
      return;
    }
    this.setZoom(zoomAround(this.range(), request.anchorMs, request.factor, this.live.now(), minimumSpanMs));
  }

  /// <summary>
  /// Shows half of the current time range. Zooming stays at the newest data while the view
  /// reaches the present, and otherwise zooms around the centre of the view.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  protected zoomIn(): void {
    this.zoom.set(zoomedRange(this.range(), this.live.now(), 0.5, minimumSpanMs));
  }

  /// <summary>
  /// Shows twice the current time range, or returns to live when that covers the whole window.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  protected zoomOut(): void {
    this.setZoom(zoomedRange(this.range(), this.live.now(), 2, minimumSpanMs));
  }

  /// <summary>
  /// Returns to the live window that follows the clock.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  protected backToLive(): void {
    this.zoom.set(null);
  }

  /// <summary>
  /// Shows a zoomed range, or the live window when the range is as long as the whole window.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="view">The wanted range.</param>
  /// <Exceptions>None.</Exceptions>
  private setZoom(view: ViewRange): void {
    this.zoom.set(view.to - view.from >= this.windowMinutes() * 60_000 ? null : view);
  }
}
