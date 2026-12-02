import { ChangeDetectionStrategy, Component } from '@angular/core';
import { MonitorChartComponent } from './monitor-chart.component';
import { TimeGraphBase } from './time-graph-base';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The card with the "Pressure vs Time" graph (FR-GRF-01, FR-GRF-02).
/// </summary>
/// <remarks>
/// Everything except the quantity, the title and the unit comes from TimeGraphBase and the shared
/// template time-graph-card.html.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-pressure-time-graph',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MonitorChartComponent],
  templateUrl: './time-graph-card.html',
  styleUrl: './time-graph-card.css',
})
export class PressureTimeGraphComponent extends TimeGraphBase {
  protected readonly quantity = 'pressure';
  protected readonly title = 'Pressure vs Time';
  protected readonly unit = 'mbar';
}
