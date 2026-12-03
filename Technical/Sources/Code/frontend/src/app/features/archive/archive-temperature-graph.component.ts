import { ChangeDetectionStrategy, Component } from '@angular/core';
import { MonitorChartComponent } from '../live-graphs/monitor-chart.component';
import { ArchiveGraphBase } from './archive-graph-base';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The card with the archived "Temperature vs Time" graph and its own zoom buttons
/// (FR-DAT-03, FR-DAT-04).
/// </summary>
/// <remarks>
/// Everything except the quantity, the title and the unit comes from ArchiveGraphBase and the
/// shared template archive-graph-card.html. The styles are the ones of the live graph cards.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-archive-temperature-graph',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MonitorChartComponent],
  templateUrl: './archive-graph-card.html',
  styleUrl: '../live-graphs/time-graph-card.css',
})
export class ArchiveTemperatureGraphComponent extends ArchiveGraphBase {
  protected readonly quantity = 'temperature';
  protected readonly title = 'Temperature vs Time';
  protected readonly unit = '°C';
}
