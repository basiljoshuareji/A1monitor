import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { ThresholdPanelComponent } from '../threshold-panel/threshold-panel.component';
import { ArchivePressureGraphComponent } from './archive-pressure-graph.component';
import { ArchiveRangePanelComponent } from './archive-range-panel.component';
import { ArchiveStateService } from './archive-state.service';
import { ArchiveTemperatureGraphComponent } from './archive-temperature-graph.component';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The Archive tab: the stored temperature and pressure of a chosen date and time range as two
/// graphs, green where a value was in range and red where it was not (FR-DAT-03, FR-DAT-04,
/// FR-DAT-06, FR-GRF-06).
/// </summary>
/// <remarks>
/// The layout is the one of the Live tab: the two graph cards fill the first column and share its
/// height, and the second column holds the "Archive" card (range and choice of limits) and, only
/// while the user has chosen "the current limits", the same Limits card as the Live tab (without
/// the reading rate), so the limits can be edited here. On a narrow window the second column moves
/// below the graphs. The state of the tab is kept in ArchiveStateService, which lives as long as
/// the page, so leaving the tab and coming back shows the same range, limit choice, zoom and data;
/// each graph card keeps its own zoom and asks the backend for its own data. The first time the
/// tab is opened it shows the last hour. A range that is refused or a database that is not available is shown in plain words and
/// does not stop the live monitoring.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-archive',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ArchiveTemperatureGraphComponent, ArchivePressureGraphComponent, ArchiveRangePanelComponent, ThresholdPanelComponent],
  template: `
    <div class="graphs">
      <app-archive-temperature-graph />
      <app-archive-pressure-graph />
    </div>
    <aside class="panel">
      <app-archive-range-panel />
      @if (state.thresholds() === 'current') {
        <app-threshold-panel [showRate]="false" [showReset]="false" />
      }
    </aside>
  `,
  styles: `
    :host {
      display: flex;
      gap: 0.75rem;
      align-items: stretch;
      flex: 1 1 0;
      min-width: 0;
      min-height: 0;
    }
    .graphs {
      flex: 2 1 0;
      min-width: 0;
      min-height: 0;
      display: grid;
      grid-template-rows: minmax(0, 1fr) minmax(0, 1fr);
      gap: 0.75rem;
    }
    .panel {
      flex: 1 1 0;
      min-width: 18rem;
      min-height: 0;
      overflow: auto;
      display: grid;
      align-content: start;
      gap: 0.75rem;
    }
    @media (max-width: 62rem) {
      :host {
        flex-direction: column;
        flex: none;
      }
      .graphs {
        flex: none;
        height: 40rem;
      }
      .panel {
        min-width: 0;
        overflow: visible;
      }
    }
  `,
})
export class ArchiveComponent {
  protected readonly state = inject(ArchiveStateService);

  /// <summary>
  /// Creates the tab. The first time it chooses the last hour; after that the range that the user
  /// chose before is kept.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  constructor() {
    if (this.state.bounds() === null) {
      this.state.chooseLast(60); //default choose last 1hour of data
    }
  }
}
