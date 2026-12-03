import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { describeDuration, timeOfDay } from '../../core/alarm-text';
import { LiveDataService } from '../../core/live-data.service';
import { AlarmEvent } from '../../core/models';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The alarm history of the Live tab (FR-ALM-05).
/// </summary>
/// <remarks>
/// The card shows only the history: the last 24 hours, newest first, with the start, the cause and
/// the duration (an alarm that is still active says so). Active alarms are not listed here,
/// because they already show as a pop-up box with the buzzer icon and an OK button (see the app
/// shell); this keeps the screen free of repeated information. Alarms are decided in the backend
/// only.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-alarm-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card" aria-label="Alarms">
      <h2>History (last 24 hours)</h2>
      @if (history().length === 0) {
        <p class="muted small">No alarms in the last 24 hours.</p>
      } @else {
        <div class="table-wrap">
          <table>
            <thead>
              <tr>
                <th scope="col">Start</th>
                <th scope="col">Cause</th>
                <th scope="col">Duration</th>
              </tr>
            </thead>
            <tbody>
              @for (a of history(); track a.id) {
                <tr>
                  <td>{{ time(a.startUtc) }}</td>
                  <td>{{ shortText(a) }}</td>
                  <td>{{ duration(a) }}{{ a.endUtc === null ? ' (active)' : '' }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </section>
  `,
  styles: `
    .small {
      font-size: 0.85rem;
    }
    .table-wrap {
      max-height: 12rem;
      overflow: auto;
    }
    table {
      border-collapse: collapse;
      width: 100%;
      font-size: 0.85rem;
    }
    th,
    td {
      text-align: left;
      padding: 0.2rem 0.4rem;
      border-bottom: 1px solid var(--border);
    }
  `,
})
export class AlarmPanelComponent {
  private readonly live = inject(LiveDataService);

  protected readonly history = computed(() => this.live.alarmHistory().slice(0, 50));

  /// <summary>Describes an alarm briefly for the history table.</summary>
  /// <returns>For example "Temperature high: 55.0 (limit 50.0)".</returns>
  /// <param name="alarm">The alarm.</param>
  /// <Exceptions>None.</Exceptions>
  protected shortText(alarm: AlarmEvent): string {
    return `${alarm.quantity} ${alarm.type === 'Low' ? 'low' : 'high'}: ${alarm.value.toFixed(1)} (limit ${alarm.limit.toFixed(1)})`;
  }

  /// <summary>Writes a time of day.</summary>
  /// <returns>For example "09:15:03".</returns>
  /// <param name="iso">The time.</param>
  /// <Exceptions>None.</Exceptions>
  protected time(iso: string): string {
    return timeOfDay(iso);
  }

  /// <summary>Writes how long an alarm lasted or has lasted so far.</summary>
  /// <returns>For example "3 min 20 s".</returns>
  /// <param name="alarm">The alarm.</param>
  /// <Exceptions>None.</Exceptions>
  protected duration(alarm: AlarmEvent): string {
    return describeDuration(alarm.startUtc, alarm.endUtc, this.live.now());
  }
}
