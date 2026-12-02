import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { LiveDataService } from '../../core/live-data.service';
import { validateSimulation } from '../../core/validation';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Sends a manual temperature and pressure to the device while it is in Simulation mode
/// (FR-SIM-01, FR-SIM-02, FR-MODE-03).
/// </summary>
/// <remarks>
/// The values are checked here first against the measuring range from the backend, and again in
/// the backend. They travel to the device and come back with the next reading, so they drive the
/// graphs and the alarms like any other reading. The "Send" button is off, with the reason in its
/// tooltip, unless the device is connected and in Simulation mode.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-simulation-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card" aria-label="Simulation input">
      <h2>Simulation input</h2>
      <p class="muted">
        In Simulation mode the device uses the values you send here instead of its sensors. They appear as the next reading and
        can start an alarm.
      </p>
      <div class="row">
        <label title="The temperature to send, in degrees Celsius."
          >Temperature (°C)
          <input type="number" step="0.1" inputmode="decimal" [value]="temperature()" (input)="temperature.set(read($event))" [class.invalid]="errors().length > 0" />
        </label>
        <label title="The pressure to send, in mbar (the same value as hPa)."
          >Pressure (mbar)
          <input type="number" step="0.1" inputmode="decimal" [value]="pressure()" (input)="pressure.set(read($event))" [class.invalid]="errors().length > 0" />
        </label>
      </div>
      @for (e of errors(); track e) {
        <p class="field-error" role="alert">{{ e }}</p>
      }
      @for (e of serverErrors(); track e) {
        <p class="field-error" role="alert">{{ e }}</p>
      }
      <div class="row">
        <span [title]="hint()">
          <button type="button" class="primary" [disabled]="!canSend()" (click)="send()">Send</button>
        </span>
        @if (sent()) {
          <span class="muted" role="status">Sent. The next reading shows these values.</span>
        }
      </div>
      @if (!available()) {
        <p class="muted">{{ hint() }}</p>
      }
    </section>
  `,
  styles: `
    :host {
      display: block;
      max-width: 40rem;
    }
    .row {
      display: flex;
      flex-wrap: wrap;
      gap: 0.75rem;
      align-items: center;
      margin: 0.6rem 0;
    }
    label {
      display: inline-flex;
      align-items: center;
      gap: 0.4rem;
    }
    input[type='number'] {
      width: 7rem;
    }
  `,
})
export class SimulationPanelComponent {
  private readonly live = inject(LiveDataService);

  protected readonly temperature = signal('25');
  protected readonly pressure = signal('650');
  protected readonly serverErrors = signal<string[]>([]);
  protected readonly sent = signal(false);

  /** True when the device is connected and in Simulation mode. */
  protected readonly available = computed(() => this.live.connection().state === 'Connected' && this.live.connection().mode === 'Simulation');

  protected readonly errors = computed(() => {
    const limits = this.live.limits();
    if (limits === null) {
      return [];
    }
    return validateSimulation(this.toNumber(this.temperature()), this.toNumber(this.pressure()), limits);
  });

  protected readonly canSend = computed(() => this.available() && this.errors().length === 0);

  protected readonly hint = computed(() => {
    const status = this.live.connection();
    if (status.state !== 'Connected') {
      return 'Connect to the device first.';
    }
    if (status.mode !== 'Simulation') {
      return 'Switch the device to Simulation mode first, with the mode switch at the top.';
    }
    if (this.errors().length > 0) {
      return 'Please correct the values first (see the messages above).';
    }
    return 'Send these values to the device.';
  });

  /// <summary>
  /// Reads the text of an input event and clears the old messages.
  /// </summary>
  /// <returns>The text of the input.</returns>
  /// <param name="event">The input event.</param>
  /// <Exceptions>None.</Exceptions>
  protected read(event: Event): string {
    this.sent.set(false);
    this.serverErrors.set([]);
    return (event.target as HTMLInputElement).value;
  }

  /// <summary>
  /// Sends the values. If the device or the backend refuses, the plain-word messages are shown.
  /// </summary>
  /// <returns>A promise that finishes when the answer arrived.</returns>
  /// <Exceptions>None.</Exceptions>
  protected async send(): Promise<void> {
    const result = await this.live.sendSimulation(this.toNumber(this.temperature()), this.toNumber(this.pressure()));
    this.sent.set(result.ok);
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
