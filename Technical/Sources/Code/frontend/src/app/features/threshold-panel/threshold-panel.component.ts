import { ChangeDetectionStrategy, Component, ElementRef, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { LiveDataService } from '../../core/live-data.service';
import { validateThresholds } from '../../core/validation';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Sets the low and high limit of temperature and pressure, and the acquisition rate
/// (FR-THR-01 to FR-THR-05, FR-ACQ-03).
/// </summary>
/// <remarks>
/// The limits are the user's own and live in the backend only; they are never sent to the device,
/// and the backend raises an alarm when a value arrives below the low or above the high limit.
/// Input is checked here first, in plain words, with the measuring range that the backend sends,
/// and the backend checks again (NFR-REL-03); its messages are shown if it refuses. "Apply" is
/// off, with a reason in its tooltip, while nothing changed or the input is not valid. The rate
/// (1 to 5 seconds) is saved as soon as it is chosen and takes effect on the next reading,
/// without a restart. The card is used on the Live tab and, without the rate (showRate is false),
/// on the Archive tab while the user colours the archive with the current limits; both cards show
/// and change the same saved limits. At the bottom of the Live tab's card is Reset to defaults
/// (FR-CFG-03): it asks for a confirmation in a dialog first, because it also changes the reading
/// rate and the two graph windows, and keeps the port settings. The Archive tab's card hides it
/// (showReset is false).
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-threshold-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card" aria-label="Limits and reading rate">
      <h2>Limits</h2>
      <p class="muted small">An alarm starts when a value is below the low or above the high limit.</p>

      <fieldset>
        <legend>Temperature (°C)</legend>
        <label title="The lowest temperature that is still fine."
          >Low
          <input type="number" step="0.1" inputmode="decimal" [value]="tLow()" (input)="tLow.set(read($event))" [class.invalid]="temperatureErrors().length > 0" [attr.aria-invalid]="temperatureErrors().length > 0" />
        </label>
        <label title="The highest temperature that is still fine."
          >High
          <input type="number" step="0.1" inputmode="decimal" [value]="tHigh()" (input)="tHigh.set(read($event))" [class.invalid]="temperatureErrors().length > 0" [attr.aria-invalid]="temperatureErrors().length > 0" />
        </label>
        @for (e of temperatureErrors(); track e) {
          <p class="field-error" role="alert">{{ e }}</p>
        }
      </fieldset>

      <fieldset>
        <legend>Pressure (mbar)</legend>
        <label title="The lowest pressure that is still fine."
          >Low
          <input type="number" step="0.1" inputmode="decimal" [value]="pLow()" (input)="pLow.set(read($event))" [class.invalid]="pressureErrors().length > 0" [attr.aria-invalid]="pressureErrors().length > 0" />
        </label>
        <label title="The highest pressure that is still fine."
          >High
          <input type="number" step="0.1" inputmode="decimal" [value]="pHigh()" (input)="pHigh.set(read($event))" [class.invalid]="pressureErrors().length > 0" [attr.aria-invalid]="pressureErrors().length > 0" />
        </label>
        @for (e of pressureErrors(); track e) {
          <p class="field-error" role="alert">{{ e }}</p>
        }
      </fieldset>

      @for (e of serverErrors(); track e) {
        <p class="field-error" role="alert">{{ e }}</p>
      }
      <div class="actions">
        <span [title]="applyHint()">
          <button type="button" class="primary" [disabled]="!canApply()" (click)="apply()">Apply</button>
        </span>
        @if (saved()) {
          <span class="muted" role="status">Saved.</span>
        }
      </div>

      @if (showRate()) {
        <label class="rate" title="How often the software asks the device for a new reading. A change takes effect on the next reading.">
          Read every
          <select [value]="rate()" (change)="changeRate($event)">
            @for (s of rateOptions(); track s) {
              <option [value]="s" [selected]="s === rate()">{{ s }} {{ s === 1 ? 'second' : 'seconds' }}</option>
            }
          </select>
        </label>
      }

      @if (showReset()) {
        <div class="defaults">
          <p class="muted small">Reset the limits, the reading rate and the two graph windows to their built-in values. The port settings stay as they are.</p>
          <button type="button" (click)="askReset()" title="Ask for confirmation, then restore the limits, the reading rate and the two graph windows to their defaults.">Reset to defaults</button>
        </div>
      }
    </section>

    @if (showReset()) {
      <dialog #confirm aria-labelledby="confirm-title">
        <h2 id="confirm-title">Reset to defaults?</h2>
        <p>The limits, the reading rate and the two graph windows will go back to their defaults. The port settings are kept. This cannot be undone.</p>
        <div class="buttons">
          <button type="button" (click)="cancelReset()">Cancel</button>
          <button type="button" class="primary" (click)="confirmReset()">Reset</button>
        </div>
      </dialog>
    }
  `,
  styles: `
    .small {
      font-size: 0.85rem;
      margin: 0 0 0.5rem;
    }
    fieldset {
      border: 1px solid var(--border);
      border-radius: 0.4rem;
      margin: 0 0 0.6rem;
      padding: 0.4rem 0.6rem 0.6rem;
      display: flex;
      flex-wrap: wrap;
      gap: 0.5rem 0.75rem;
    }
    legend {
      padding: 0 0.3rem;
      font-size: 0.85rem;
      color: var(--muted);
    }
    label {
      display: inline-flex;
      align-items: center;
      gap: 0.4rem;
    }
    input[type='number'] {
      width: 6rem;
    }
    .actions {
      display: flex;
      align-items: center;
      gap: 0.5rem;
      margin-bottom: 0.75rem;
    }
    .field-error {
      flex-basis: 100%;
    }
    .rate {
      border-top: 1px solid var(--border);
      padding-top: 0.6rem;
      display: flex;
    }
    .defaults {
      border-top: 1px solid var(--border);
      margin-top: 0.75rem;
      padding-top: 0.6rem;
    }
    dialog {
      border: 1px solid var(--border);
      border-radius: var(--radius);
      max-width: 28rem;
    }
    dialog::backdrop {
      background: rgb(20 30 45 / 40%);
    }
    .buttons {
      display: flex;
      justify-content: flex-end;
      gap: 0.5rem;
    }
  `,
})
export class ThresholdPanelComponent {
  private readonly live = inject(LiveDataService);

  /** False hides the reading rate (the Archive tab has no reading rate). */
  readonly showRate = input(true);
  /** False hides Reset to defaults (it belongs to the Live tab's card only). */
  readonly showReset = input(true);

  /** The confirmation dialog of Reset to defaults; absent while showReset is false. */
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('confirm');

  protected readonly tLow = signal('');
  protected readonly tHigh = signal('');
  protected readonly pLow = signal('');
  protected readonly pHigh = signal('');
  protected readonly serverErrors = signal<string[]>([]);
  protected readonly saved = signal(false);

  protected readonly rate = computed(() => this.live.settings()?.acquisitionRateSeconds ?? 1);
  protected readonly rateOptions = computed(() => {
    const limits = this.live.limits();
    const min = limits?.rateMinSeconds ?? 1;
    const max = limits?.rateMaxSeconds ?? 5;
    return Array.from({ length: max - min + 1 }, (_, i) => min + i);
  });

  protected readonly temperatureErrors = computed(() => this.check('temperature', this.tLow(), this.tHigh()));
  protected readonly pressureErrors = computed(() => this.check('pressure', this.pLow(), this.pHigh()));

  /** True when the fields differ from the saved limits. */
  protected readonly dirty = computed(() => {
    const s = this.live.settings();
    return (
      s !== null &&
      (Number(this.tLow()) !== s.temperature.low ||
        Number(this.tHigh()) !== s.temperature.high ||
        Number(this.pLow()) !== s.pressure.low ||
        Number(this.pHigh()) !== s.pressure.high)
    );
  });

  protected readonly canApply = computed(() => this.dirty() && this.temperatureErrors().length === 0 && this.pressureErrors().length === 0);

    /// <summary>
  /// The hint for the Apply button. It says why the button is disabled (settings still loading,
  /// nothing changed, or limits with errors), or what Apply will do when it is enabled.
  /// </summary>
  /// <remarks>
  /// The cases are checked in this order and the first match wins, so it follows the same
  /// conditions as canApply.
  /// </remarks>
  protected readonly applyHint = computed(() => {
    if (this.live.settings() === null) {
      return 'The settings are still loading.';
    }
    if (!this.dirty()) {
      return 'Nothing has been changed.';
    }
    if (this.temperatureErrors().length + this.pressureErrors().length > 0) {
      return 'Please correct the limits first (see the messages above).';
    }
    return 'Save these limits. A value outside them starts an alarm.';
  });

  /// <summary>
  /// Creates the panel. Whenever the saved settings change, the fields show them.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  constructor() {
    effect(() => {
      const s = this.live.settings();
      if (s !== null) {
        untracked(() => this.fill());
      }
    });
  }

  /// <summary>
  /// Reads the number out of an input event.
  /// </summary>
  /// <returns>The text of the input, which is turned into a number when it is checked.</returns>
  /// <param name="event">The input event.</param>
  /// <Exceptions>None.</Exceptions>
  protected read(event: Event): string {
    this.saved.set(false);
    this.serverErrors.set([]);
    return (event.target as HTMLInputElement).value;
  }

  /// <summary>
  /// Saves the limits. If the backend refuses, its plain-word messages are shown.
  /// </summary>
  /// <returns>A promise that finishes when the answer arrived.</returns>
  /// <Exceptions>None.</Exceptions>
  protected async apply(): Promise<void> {
    const result = await this.live.applyThresholds(
      { low: Number(this.tLow()), high: Number(this.tHigh()) },
      { low: Number(this.pLow()), high: Number(this.pHigh()) },
    );
    this.saved.set(result.ok);
    this.serverErrors.set(result.ok ? [] : result.errors);
  }

  /// <summary>
  /// Saves the chosen acquisition rate.
  /// </summary>
  /// <returns>A promise that finishes when the answer arrived.</returns>
  /// <param name="event">The change event of the drop-down.</param>
  /// <Exceptions>None; a failure is shown as a notice.</Exceptions>
  protected async changeRate(event: Event): Promise<void> {
    const result = await this.live.applyRate(Number((event.target as HTMLSelectElement).value));
    if (!result.ok) {
      this.live.addNotice('Warning', result.errors.join(' '));
    }
  }

  /// <summary>
  /// Opens the confirmation dialog of Reset to defaults.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  protected askReset(): void {
    this.dialog()?.nativeElement.showModal();
  }

  /// <summary>
  /// Closes the dialog without changing anything.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  protected cancelReset(): void {
    this.dialog()?.nativeElement.close();
  }

  /// <summary>
  /// Closes the dialog and restores the defaults. The fields follow the new settings by themselves,
  /// so a reset that worked shows no message; only a failure is shown.
  /// </summary>
  /// <returns>A promise that finishes when the answer arrived.</returns>
  /// <Exceptions>None; a failure is shown as a notice.</Exceptions>
  protected async confirmReset(): Promise<void> {
    this.dialog()?.nativeElement.close();
    const result = await this.live.resetSettings();
    if (!result.ok) {
      this.live.addNotice('Warning', result.errors.join(' '));
    }
  }

  /// <summary>
  /// Checks one quantity's two fields with the backend's limits.
  /// </summary>
  /// <returns>Plain-word messages; empty when valid or while the limits are still loading.</returns>
  /// <param name="quantity">"temperature" or "pressure".</param>
  /// <param name="low">The text of the low field.</param>
  /// <param name="high">The text of the high field.</param>
  /// <Exceptions>None.</Exceptions>
  private check(quantity: 'temperature' | 'pressure', low: string, high: string): string[] {
    const limits = this.live.limits();
    if (limits === null || (low === '' && high === '' && this.live.settings() === null)) {
      return [];
    }
    return validateThresholds(quantity, low.trim() === '' ? Number.NaN : Number(low), high.trim() === '' ? Number.NaN : Number(high), limits);
  }

  /// <summary>
  /// Copies the saved limits into the four fields.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  private fill(): void {
    const s = this.live.settings();
    if (s === null) {
      return;
    }
    this.tLow.set(String(s.temperature.low));
    this.tHigh.set(String(s.temperature.high));
    this.pLow.set(String(s.pressure.low));
    this.pHigh.set(String(s.pressure.high));
  }
}
