import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { timeOfDay } from '../../core/alarm-text';
import { LiveDataService } from '../../core/live-data.service';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The latest temperature, pressure and 4-20 mA value as large numbers with units (FR-ACQ-02).
/// </summary>
/// <remarks>
/// A number is green while its quantity is in range and red while it is out of range, using the
/// flags that the backend decided (never a comparison here); the word "in range" or "out of
/// range" is shown too, so colour is not the only signal. When no new reading has arrived for
/// three acquisition intervals the numbers are dimmed and a "stale" notice with the age of the
/// reading is shown, because the backend keeps the last reading while the device is silent.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-current-values',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card" aria-label="Current values">
      <h2>Current values</h2>
      @if (sample(); as s) {
        <div class="values" [class.stale]="stale()">
          <div class="value" title="The latest temperature in degrees Celsius.">
            <span class="label">Temperature</span>
            <strong [class.ok]="s.temperatureInRange" [class.bad]="!s.temperatureInRange">{{ s.temperature.toFixed(2) }} °C</strong>
            <span class="state" [class.ok]="s.temperatureInRange" [class.bad]="!s.temperatureInRange">{{ s.temperatureInRange ? 'in range' : 'out of range' }}</span>
          </div>
          <div class="value" title="The latest pressure in mbar, which is the same value as hPa.">
            <span class="label">Pressure</span>
            <strong [class.ok]="s.pressureInRange" [class.bad]="!s.pressureInRange">{{ s.pressure.toFixed(2) }} mbar</strong>
            <span class="state" [class.ok]="s.pressureInRange" [class.bad]="!s.pressureInRange">{{ s.pressureInRange ? 'in range' : 'out of range' }}</span>
          </div>
          <div class="value" title="The pressure as a 4-20 mA signal: 4 mA at the low end of the pressure range and 20 mA at the high end.">
            <span class="label">Current loop</span>
            <strong>{{ s.currentMa.toFixed(2) }} mA</strong>
            <span class="state muted">4 to 20 mA</span>
          </div>
        </div>
        <p class="muted small">
          Last reading at {{ time() }} ({{ s.mode }} mode)
          @if (stale()) {
            <span class="stale-note"> &ndash; stale: no new reading for {{ age() }} s</span>
          }
        </p>
      } @else {
        <p class="muted">No reading yet. Connect to the device to see live values.</p>
      }
    </section>
  `,
  styles: `
    .values {
      display: grid;
      gap: 0.6rem;
    }
    .value {
      display: grid;
      grid-template-columns: 1fr auto;
      align-items: baseline;
      column-gap: 0.5rem;
    }
    .label {
      color: var(--muted);
      grid-column: 1 / -1;
      font-size: 0.8rem;
    }
    strong {
      font-size: 1.7rem;
      font-variant-numeric: tabular-nums;
    }
    .state {
      font-size: 0.85rem;
    }
    .stale {
      opacity: 0.5;
    }
    .small {
      font-size: 0.85rem;
      margin: 0.5rem 0 0;
    }
    .stale-note {
      color: var(--warn);
      font-weight: 600;
    }
  `,
})
export class CurrentValuesComponent {
  private readonly live = inject(LiveDataService);

  protected readonly sample = this.live.latest;
  protected readonly stale = this.live.stale;
  protected readonly time = computed(() => {
    const s = this.sample();
    return s === null ? '' : timeOfDay(s.timestampUtc);
  });
  protected readonly age = computed(() => {
    const s = this.sample();
    return s === null ? 0 : Math.round((this.live.now() - Date.parse(s.timestampUtc)) / 1000);
  });
}
