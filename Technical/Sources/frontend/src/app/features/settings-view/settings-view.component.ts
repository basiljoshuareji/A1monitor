import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, viewChild } from '@angular/core';
import { LiveDataService } from '../../core/live-data.service';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The Settings tab: the graph window, the state of the backend and the reset to defaults
/// (FR-CFG-01, FR-CFG-03, FR-CFG-05, FR-CFG-06, FR-DAT-05).
/// </summary>
/// <remarks>
/// Settings are loaded from the backend when the page opens, so the previous session comes back
/// by itself. A warning appears when the settings file was missing or damaged and the defaults
/// were used. Resetting asks for a confirmation in a dialog first, because it also changes the
/// limits, the reading rate and the port settings. The page also tells the user when the live
/// connection to the backend is down or the database cannot be reached.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-settings-view',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card" aria-label="Settings">
      <h2>Settings</h2>

      @if (warning(); as w) {
        <p class="field-error" role="alert">{{ w }}</p>
      }

      <div class="row">
        <label title="How much time the live graphs show. The choice is remembered for the next start.">
          Live graph window
          <select [value]="windowMinutes()" (change)="changeWindow($event)">
            @for (option of windowOptions(); track option) {
              <option [value]="option" [selected]="option === windowMinutes()">{{ option / 60 === 1 ? '1 hour' : option / 60 + ' hours' }}</option>
            }
          </select>
        </label>
      </div>

      <h3>Status</h3>
      <ul class="status">
        <li>
          Live connection to the backend:
          <strong>{{ link() === 'online' ? 'working' : link() === 'reconnecting' ? 'being restored' : 'not available' }}</strong>
        </li>
        <li>
          Database:
          <strong>{{ databaseAvailable() ? 'available' : 'not available (live monitoring continues, readings are not saved)' }}</strong>
        </li>
      </ul>

      <h3>Defaults</h3>
      <p class="muted">Reset the limits, the reading rate, the port settings and the graph window to their built-in values.</p>
      <button type="button" (click)="askReset()" title="Ask for confirmation, then restore all settings to their defaults.">Reset to defaults&hellip;</button>
    </section>

    <dialog #confirm aria-labelledby="confirm-title">
      <h2 id="confirm-title">Reset all settings?</h2>
      <p>The limits, the reading rate, the port settings and the graph window will go back to their defaults. This cannot be undone.</p>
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
    .status {
      margin: 0;
      padding-left: 1.2rem;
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
  protected readonly link = this.live.link;
  protected readonly databaseAvailable = this.live.databaseAvailable;
  protected readonly windowMinutes = computed(() => this.live.settings()?.display.graphWindowMinutes ?? 60);
  protected readonly windowOptions = computed(() => this.live.limits()?.graphWindowMinutes ?? [60, 360, 720]);

  /// <summary>
  /// Saves the chosen graph window.
  /// </summary>
  /// <returns>A promise that finishes when the answer arrived.</returns>
  /// <param name="event">The change event of the drop-down.</param>
  /// <Exceptions>None; a failure is shown as a notice.</Exceptions>
  protected async changeWindow(event: Event): Promise<void> {
    const result = await this.live.applyGraphWindow(Number((event.target as HTMLSelectElement).value));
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
    this.live.addNotice(result.ok ? 'Info' : 'Warning', result.ok ? 'All settings were reset to their defaults.' : result.errors.join(' '));
  }
}
