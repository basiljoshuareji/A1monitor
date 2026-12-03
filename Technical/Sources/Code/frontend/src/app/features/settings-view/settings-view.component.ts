import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, viewChild } from '@angular/core';
import { LiveDataService } from '../../core/live-data.service';
import { Quantity } from '../../core/models';
import { windowLabel } from '../../core/window-label';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The Settings tab: the window of each live graph, the current port settings (read only) and the reset to
/// defaults (FR-CFG-01, FR-CFG-03, FR-CFG-05, FR-CFG-06).
/// </summary>
/// <remarks>
/// Settings are loaded from the backend when the page opens, so the previous session comes back
/// by itself. A warning appears when the settings file was missing or damaged and the defaults
/// were used. Resetting asks for a confirmation in a dialog first, because it also changes the
/// limits, the reading rate and the two graph windows. The port settings are kept. The current port
/// settings are shown under their
/// own heading and cannot be edited here; they are changed in the Port Settings panel at the top
/// while the device is disconnected. Problems with the backend link or the database are reported
/// as notices, not on this page.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-settings-view',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card" aria-label="Settings">
      @if (warning(); as w) {
        <p class="field-error" role="alert">{{ w }}</p>
      }

      <div class="row">
        <label title="How much time the live temperature graph shows. The choice is remembered for the next start.">
          Temperature graph window
          <select [value]="temperatureWindow()" (change)="changeWindow('temperature', $event)">
            @for (option of windowOptions(); track option) {
              <option [value]="option" [selected]="option === temperatureWindow()">{{ label(option) }}</option>
            }
          </select>
        </label>
      </div>
      <div class="row">
        <label title="How much time the live pressure graph shows. The choice is remembered for the next start.">
          Pressure graph window
          <select [value]="pressureWindow()" (change)="changeWindow('pressure', $event)">
            @for (option of windowOptions(); track option) {
              <option [value]="option" [selected]="option === pressureWindow()">{{ label(option) }}</option>
            }
          </select>
        </label>
      </div>

      <h3>Current port settings</h3>
      @if (portRows(); as rows) {
        <dl class="port" title="These are the settings that the next Connect uses. Change them with Port Settings at the top, while disconnected.">
          @for (row of rows; track row.label) {
            <dt>{{ row.label }}</dt>
            <dd>{{ row.value }}</dd>
          }
        </dl>
      } @else {
        <p class="muted">The settings are still loading.</p>
      }

      <h3>Defaults</h3>
      <p class="muted">Reset the limits, the reading rate and the two graph windows to their built-in values. The port settings stay as they are.</p>
      <button type="button" (click)="askReset()" title="Ask for confirmation, then restore the limits, the reading rate and the two graph windows to their defaults.">Reset to defaults</button>
    </section>

    <dialog #confirm aria-labelledby="confirm-title">
      <h2 id="confirm-title">Reset to defaults?</h2>
      <p>The limits, the reading rate and the two graph windows will go back to their defaults. The port settings are kept. This cannot be undone.</p>
      <div class="buttons">
        <button type="button" (click)="cancelReset()">Cancel</button>
        <button type="button" class="primary" (click)="confirmReset()">Reset</button>
      </div>
    </dialog>
  `,
  styles: `
    :host {
      display: block;
      max-width: 40rem;
    }
    h3 {
      font-size: 0.9rem;
      margin: 1rem 0 0.35rem;
    }
    .row {
      margin: 0.5rem 0;
    }
    label {
      display: inline-flex;
      align-items: center;
      gap: 0.5rem;
    }
    .port {
      display: grid;
      grid-template-columns: max-content 1fr;
      gap: 0.25rem 1rem;
      margin: 0;
    }
    .port dt {
      color: var(--muted);
    }
    .port dd {
      margin: 0;
      font-weight: 600;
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
export class SettingsViewComponent {
  private readonly live = inject(LiveDataService);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('confirm');

  protected readonly warning = this.live.settingsWarning;
  protected readonly label = windowLabel;
  protected readonly temperatureWindow = computed(() => this.live.settings()?.display.temperatureWindowMinutes ?? 60);
  protected readonly pressureWindow = computed(() => this.live.settings()?.display.pressureWindowMinutes ?? 60);
  protected readonly windowOptions = computed(() => this.live.limits()?.graphWindowMinutes ?? [30, 60, 180]);

  /** The saved port settings as label and value pairs; null while the settings are loading. */
  protected readonly portRows = computed(() => {
    const c = this.live.settings()?.connection;
    if (!c) {
      return null;
    }
    const stopBits = c.stopBits === 'One' ? '1' : c.stopBits === 'OnePointFive' ? '1.5' : c.stopBits === 'Two' ? '2' : String(c.stopBits);
    return [
      { label: 'Port', value: c.portName ? c.portName : 'Not chosen yet' },
      { label: 'Baud rate', value: String(c.baudRate) },
      { label: 'Data bits', value: String(c.dataBits) },
      { label: 'Parity', value: String(c.parity) },
      { label: 'Stop bits', value: stopBits },
    ];
  });

  /// <summary>
  /// Saves the chosen window of one live graph.
  /// </summary>
  /// <returns>A promise that finishes when the answer arrived.</returns>
  /// <param name="quantity">The graph: temperature or pressure.</param>
  /// <param name="event">The change event of the drop-down.</param>
  /// <Exceptions>None; a failure is shown as a notice.</Exceptions>
  protected async changeWindow(quantity: Quantity, event: Event): Promise<void> {
    const result = await this.live.applyGraphWindow(quantity, Number((event.target as HTMLSelectElement).value));
    if (!result.ok) {
      this.live.addNotice('Warning', result.errors.join(' '));
    }
  }

  /// <summary>
  /// Opens the confirmation dialog.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  protected askReset(): void {
    this.dialog().nativeElement.showModal();
  }

  /// <summary>
  /// Closes the dialog without changing anything.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  protected cancelReset(): void {
    this.dialog().nativeElement.close();
  }

  /// <summary>
  /// Closes the dialog and restores the defaults.
  /// </summary>
  /// <returns>A promise that finishes when the answer arrived.</returns>
  /// <Exceptions>None; the outcome is shown as a notice.</Exceptions>
  protected async confirmReset(): Promise<void> {
    this.dialog().nativeElement.close();
    const result = await this.live.resetSettings();
    this.live.addNotice(result.ok ? 'Info' : 'Warning', result.ok ? 'The limits, the reading rate and the two graph windows were reset to their defaults.' : result.errors.join(' '));
  }
}
