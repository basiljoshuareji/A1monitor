import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { describeAlarm, describeDuration, timeOfDay } from '../../core/alarm-text';
import { LiveDataService } from '../../core/live-data.service';
import { AlarmEvent } from '../../core/models';
import { BuzzerIconComponent } from '../../shared/buzzer-icon.component';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The buzzer icon, the active alarms with their cause, and the alarm history
/// (FR-ALM-02 to FR-ALM-05).
/// </summary>
/// <remarks>
/// The buzzer icon shows while any value is out of range, whether or not the alarm was
/// acknowledged, and makes no sound. Each active alarm states its cause in plain words
/// ("Temperature above the high limit: 55.0 °C is above 50.0 °C"). Acknowledging an alarm hides
/// the banner for that event only and keeps it in the history; a new alarm shows again. The
/// history lists the last 24 hours, newest first, with start, end and duration. Alarms are decided
/// in the backend only.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-alarm-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [BuzzerIconComponent],
  template: `
    <section class="card" aria-label="Alarms">
      <h2>
        Alarms
        <app-buzzer-icon [active]="buzzerOn()" />
        <span class="state" [class.bad]="buzzerOn()" [class.muted]="!buzzerOn()">{{ buzzerOn() ? 'Out of range' : 'All in range' }}</span>
      </h2>

      @if (active().length === 0) {
        <p class="muted">No active alarm.</p>
      } @else {
        <ul class="active">
          @for (a of active(); track a.id + '-' + a.startUtc) {
            <li>
              <span class="bad">{{ text(a) }}</span>
              <span class="muted small"> since {{ time(a.startUtc) }}</span>
              @if (a.acknowledged) {
                <span class="muted small"> (acknowledged)</span>
              } @else if (a.id > 0) {
                <button type="button" (click)="acknowledge(a)" title="Hide the alarm banner for this alarm. It stays in the history.">Acknowledge</button>
              }
            </li>
          }
        </ul>
      }

      <h3>History (last 24 hours)</h3>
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
    h2 {
      display: flex;
      align-items: center;
      gap: 0.5rem;
    }
    h3 {
      font-size: 0.9rem;
      margin: 0.75rem 0 0.35rem;
    }
    .state {
      font-size: 0.85rem;
      font-weight: 500;
    }
    .active {
      list-style: none;
      margin: 0;
      padding: 0;
      display: grid;
      gap: 0.4rem;
    }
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

  protected readonly buzzerOn = this.live.buzzerOn;
  protected readonly active = this.live.activeAlarms;
  protected readonly history = computed(() => this.live.alarmHistory().slice(0, 50));

  /// <summary>Describes an alarm with its cause.</summary>
  /// <returns>The cause in plain words.</returns>
  /// <param name="alarm">The alarm.</param>
  /// <Exceptions>None.</Exceptions>
  protected text(alarm: AlarmEvent): string {
    return describeAlarm(alarm);
  }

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

  /// <summary>Acknowledges an alarm; a failure is shown as a notice.</summary>
  /// <returns>A promise that finishes when the answer arrived.</returns>
  /// <param name="alarm">The alarm.</param>
  /// <Exceptions>None.</Exceptions>
  protected async acknowledge(alarm: AlarmEvent): Promise<void> {
    const result = await this.live.acknowledge(alarm.id);
    if (!result.ok) {
      this.live.addNotice('Warning', result.errors.join(' '));
    }
  }
}
