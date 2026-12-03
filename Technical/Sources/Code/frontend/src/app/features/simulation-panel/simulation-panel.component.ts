import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { LiveDataService } from '../../core/live-data.service';
import { validateSimulation } from '../../core/validation';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Sets a manual temperature and pressure on the device while it is in Simulation mode
/// (FR-SIM-01, FR-SIM-02, FR-MODE-03).
/// </summary>
/// <remarks>
/// The card is shown by the shell at the top of the side column of the Live tab, above the current
/// values, only while the device is connected and in Simulation mode; in Runtime mode it is not
/// there. The values are checked here first against the measuring range from the backend, and again
/// in the backend. They travel to the device, and the backend then holds them: every live reading
/// shows these values, and they drive the graphs and the alarms, until the user switches back to
/// Runtime mode. The "Set" button is off, with the reason in its tooltip, while a value is wrong.
/// The card stays after Set, so the values can be changed again.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-simulation-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card" aria-label="Simulation input">
      <h2>Simulation input</h2>
      <p class="muted">The device uses these values instead of its sensors, until you switch back to Runtime mode.</p>
      <label title="The temperature to set, in degrees Celsius."
        >Temperature (°C)
        <input type="number" step="0.1" inputmode="decimal" [value]="temperature()" (input)="temperature.set(read($event))" [class.invalid]="errors().length > 0" />
      </label>
      <label title="The pressure to set, in mbar (the same value as hPa)."
        >Pressure (mbar)
        <input type="number" step="0.1" inputmode="decimal" [value]="pressure()" (input)="pressure.set(read($event))" [class.invalid]="errors().length > 0" />
      </label>
      @for (e of errors(); track e) {
        <p class="field-error" role="alert">{{ e }}</p>
      }
      @for (e of serverErrors(); track e) {
        <p class="field-error" role="alert">{{ e }}</p>
      }
      <span class="set" [title]="hint()">
        <button type="button" class="primary" [disabled]="!canSet()" (click)="set()">Set</button>
      </span>
    </section>
  `,
  styles: `
    :host {
      display: block;
    }
    label {
      display: grid;
      gap: 0.2rem;
      margin: 0.6rem 0;
    }
    input[type='number'] {
      width: 100%;
      box-sizing: border-box;
    }
    .set {
      display: block;
    }
    .set button {
      width: 100%;
    }
  `,
})
export class SimulationPanelComponent {
  private readonly live = inject(LiveDataService);

  protected readonly temperature = signal('25');
  protected readonly pressure = signal('650');
  protected readonly serverErrors = signal<string[]>([]);

  /** True when the device is connected and in Simulation mode (the shell shows the card only then; this is a safety check). */
  protected readonly available = computed(() => this.live.connection().state === 'Connected' && this.live.connection().mode === 'Simulation');

  protected readonly errors = computed(() => {
    const limits = this.live.limits();
    if (limits === null) {
      return [];
    }
    return validateSimulation(this.toNumber(this.temperature()), this.toNumber(this.pressure()), limits);
  });

  protected readonly canSet = computed(() => this.available() && this.errors().length === 0);

  protected readonly hint = computed(() => {
    if (!this.available()) {
      return 'The device must be connected and in Simulation mode.';
    }
    if (this.errors().length > 0) {
      return 'Please correct the values first (see the messages above).';
    }
    return 'Set these values on the device.';
  });

  /// <summary>
  /// Reads the text of an input event and clears the old messages.
  /// </summary>
  /// <returns>The text of the input.</returns>
  /// <param name="event">The input event.</param>
  /// <Exceptions>None.</Exceptions>
  protected read(event: Event): string {
    this.serverErrors.set([]);
    return (event.target as HTMLInputElement).value;
  }

  /// <summary>
  /// Sets the values on the device. If the device or the backend refuses, the plain-word messages
  /// are shown.
  /// </summary>
  /// <returns>A promise that finishes when the answer arrived.</returns>
  /// <Exceptions>None.</Exceptions>
  protected async set(): Promise<void> {
    const result = await this.live.sendSimulation(this.toNumber(this.temperature()), this.toNumber(this.pressure()));
    this.serverErrors.set(result.ok ? [] : result.errors);
  }

  /// <summary>
  /// Turns the text of a field into a number; an empty field becomes NaN so it is reported.
  /// </summary>
  /// <returns>The number, or NaN.</returns>
  /// <param name="text">The text of the field.</param>
  /// <Exceptions>None.</Exceptions>
  private toNumber(text: string): number {
    return text.trim() === '' ? Number.NaN : Number(text);
  }
}
