import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { LiveDataService } from '../../core/live-data.service';
import { PressureTimeGraphComponent } from './pressure-time-graph.component';
import { TemperatureTimeGraphComponent } from './temperature-time-graph.component';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The live graphs area: the temperature and the pressure graph cards (FR-GRF-02, FR-GRF-03,
/// FR-GRF-05, FR-GRF-06).
/// </summary>
/// <remarks>
/// This component only places the two cards, which share the height equally and fill the space
/// that the parent gives this component, and shows a note while there are no readings. Each card
/// owns its own window choice (the last 30 minutes, 1 hour or 3 hours, saved in the settings) and
/// its own zoom in, zoom out and "Back to live" buttons and mouse wheel zoom, so one graph can be
/// zoomed, or show another window, while the other stays as it is (see TimeGraphBase).
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-live-graphs',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TemperatureTimeGraphComponent, PressureTimeGraphComponent],
  template: `
    <section class="area" aria-label="Live graphs">
      @if (empty()) {
        <p class="muted note">No readings yet. Connect to the device to see live values.</p>
      }
      <div class="cards">
        <app-temperature-time-graph />
        <app-pressure-time-graph />
      </div>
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

  protected readonly empty = computed(() => {
    this.live.bufferVersion();
    return this.live.buffer.count === 0;
  });

}
