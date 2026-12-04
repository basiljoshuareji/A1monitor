import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { LiveDataService } from '../../core/live-data.service';
import { DeviceMode, Parity, StopBits } from '../../core/models';

/** The baud rates in the drop-down. */
const baudRates = [9600, 19200, 38400, 57600, 115200];

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The top bar's connection controls: the Port Settings panel, Connect or Disconnect, the mode
/// switch and the connection status (FR-CONN-01, FR-CONN-03 to FR-CONN-06, FR-MODE-01 to FR-MODE-03).
/// </summary>
/// <remarks>
/// All five serial parameters can be set (port, baud rate, data bits, parity, stop bits) and are
/// used on connect; they start with the values saved from the last session. They change rarely, so
/// they are in the Port Settings panel, which is closed on load; the choices are kept while it is
/// closed. The mode switch and the status chip are together at the right end of the bar, the mode
/// switch just before the status. While connected the Port Settings button stays but is disabled (and an open panel
/// closes), until the user disconnects; its tooltip then points to the Settings tab, where the saved values can be read.
/// Connect, the status and the mode buttons are always visible. The mode switch shows the mode
/// that the device reports; after every connect that is Runtime. The status is plain block letters
/// with no container and has two states only: CONNECTED (blue) and DISCONNECTED (grey); connecting, a
/// connection problem and a device that stopped answering (the port stays open, Disconnect stays available, the mode
/// buttons are disabled, and the app resumes by itself when the device answers again) all show DISCONNECTED,
/// and the port name is not shown. The status has a fixed width (an invisible copy of the longest text), so the mode buttons never move when it changes. The colours are blue and grey
/// on purpose: green and red are reserved for in range and out of range. Every control has a tooltip, and a disabled control says why. Failures are shown as
/// notices in plain words.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-connection-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="bar" role="group" aria-label="Connection">
      <div class="left">
      <div class="settings">
        <span [title]="portSettingsHint()">
          <button type="button" class="toggle" (click)="open.set(!open())" [disabled]="connected()" [attr.aria-expanded]="open()" aria-controls="port-settings-panel">
            Port Settings
          </button>
        </span>
        @if (open()) {
          <div class="more" id="port-settings-panel" role="group" aria-label="Port settings">
            <div class="row">
              <label title="The serial port that the device or the simulator is connected to.">
                Port
                <select [value]="port()" (change)="port.set(value($event))" [disabled]="busy() || connected()">
                  <option value="" [selected]="port() === ''">Choose&hellip;</option>
                  @for (p of portOptions(); track p) {
                    <option [value]="p" [selected]="p === port()">{{ p }}</option>
                  }
                </select>
              </label>
              <button type="button" (click)="refresh()" [disabled]="connected()" [title]="connected() ? 'Disconnect first to change the port.' : 'Look for serial ports again.'">Refresh</button>
            </div>
            <label title="The speed of the serial connection. It must match the device.">
              Baud rate
              <select [value]="baud()" (change)="baud.set(number($event))" [disabled]="busy() || connected()">
                @for (b of baudOptions; track b) {
                  <option [value]="b" [selected]="b === baud()">{{ b }}</option>
                }
              </select>
            </label>
            <label title="Data bits per character, normally 8."
              >Data bits
              <select [value]="dataBits()" (change)="dataBits.set(number($event))" [disabled]="busy() || connected()">
                @for (d of [5, 6, 7, 8]; track d) {
                  <option [value]="d" [selected]="d === dataBits()">{{ d }}</option>
                }
              </select>
            </label>
            <label title="Parity check, normally None."
              >Parity
              <select [value]="parity()" (change)="setParity($event)" [disabled]="busy() || connected()">
                @for (p of parities; track p) {
                  <option [value]="p" [selected]="p === parity()">{{ p }}</option>
                }
              </select>
            </label>
            <label title="Stop bits, normally 1."
              >Stop bits
              <select [value]="stopBits()" (change)="setStopBits($event)" [disabled]="busy() || connected()">
                <option value="One" [selected]="stopBits() === 'One'">1</option>
                <option value="OnePointFive" [selected]="stopBits() === 'OnePointFive'">1.5</option>
                <option value="Two" [selected]="stopBits() === 'Two'">2</option>
              </select>
            </label>
          </div>
        }
      </div>

      @if (connected()) {
        <button type="button" (click)="disconnect()" [disabled]="busy()" title="Close the connection and release the port.">Disconnect</button>
      } @else {
        <span [title]="connectHint()">
          <button type="button" class="primary" (click)="connect()" [disabled]="!canConnect()">Connect</button>
        </span>
      }
      </div>

      <div class="mode" role="group" aria-label="Device mode">
        <span class="muted">Mode</span>
        @for (m of modes; track m) {
          <span [title]="modeHint(m)">
            <button
              type="button"
              [class.primary]="deviceMode() === m"
              [class.active]="connected() && deviceMode() === m"
              [attr.aria-pressed]="deviceMode() === m"
              [disabled]="!answering() || busy() || deviceMode() === m"
              (click)="setMode(m)"
            >
              {{ m }}
            </button>
          </span>
        }
      </div>

      <span class="status" [class]="'status ' + statusClass()" role="status" [title]="statusTitle()">
        <span class="label"><span class="dot" aria-hidden="true"></span>{{ statusText() }}</span>
        <!-- Invisible copy of the longest text: it keeps the status the same width, so the mode buttons never move. -->
        <span class="label ghost" aria-hidden="true"><span class="dot"></span>DISCONNECTED</span>
      </span>
    </div>
  `,
  styles: `
    :host {
      display: block;
      flex: 1 1 auto;
      min-width: 0;
    }
    .bar {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 0.6rem 0.9rem;
      width: 100%;
    }
    .left {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 0.6rem 0.9rem;
    }

    label {
      display: inline-flex;
      align-items: center;
      gap: 0.4rem;
    }
    .settings {
      position: relative;
    }
    .toggle[aria-expanded='true'] {
      background: var(--accent-soft);
      border-color: var(--accent);
      color: var(--accent);
    }
    .row {
      display: flex;
      align-items: center;
      gap: 0.5rem;
    }
    .more {
      position: absolute;
      z-index: 5;
      top: 2.4rem;
      left: 0;
      display: grid;
      gap: 0.5rem;
      min-width: 16rem;
      padding: 0.75rem;
      background: var(--surface);
      border: 1px solid var(--border);
      border-radius: var(--radius);
      box-shadow: var(--shadow);
    }
    /* Block letters on the page itself: no pill, no border, no background. */
    .status {
      display: inline-grid;
      font-weight: 700;
      letter-spacing: 0.06em;
      color: var(--muted);
    }
    .label {
      grid-area: 1 / 1;
      justify-self: end;
      display: inline-flex;
      align-items: center;
      gap: 0.4rem;
    }
    .ghost {
      visibility: hidden;
    }
    .dot {
      width: 0.6rem;
      height: 0.6rem;
      border-radius: 50%;
      background: var(--muted);
    }
    .status.connected {
      color: var(--accent);
    }
    .status.connected .dot {
      background: var(--accent);
    }
    .mode {
      margin-left: auto;
      display: inline-flex;
      align-items: center;
      gap: 0.35rem;
    }
    /* The mode that is on is a disabled button (it cannot be chosen again), but it keeps the full blue like the Show button. */
    .mode button.active:disabled {
      opacity: 1;
      cursor: default;
    }
  `,
})
export class ConnectionPanelComponent {
  private readonly live = inject(LiveDataService);

  protected readonly baudOptions = baudRates;
  protected readonly parities: Parity[] = ['None', 'Odd', 'Even', 'Mark', 'Space'];
  protected readonly modes: DeviceMode[] = ['Runtime', 'Simulation'];

  protected readonly port = signal('');
  protected readonly baud = signal(9600);
  protected readonly dataBits = signal(8);
  protected readonly parity = signal<Parity>('None');
  protected readonly stopBits = signal<StopBits>('One');
  /** True while a connect, disconnect or mode request is running. */
  protected readonly busy = signal(false); //a double click on connect can't send the same request twice.
  /** True while the Port Settings panel is open. It is closed on load and while connected. */
  protected readonly open = signal(false);

  private readonly status = this.live.connection; // conection is "disconnected" by defualt
  protected readonly connected = computed(() => this.status().state === 'Connected');
  /** True when the port is open and the device answers; false while the device is silent (the status then says DISCONNECTED). */
  protected readonly answering = computed(() => this.connected() && this.status().deviceAnswering);
  protected readonly deviceMode = computed(() => this.status().mode);

  /** The ports to offer: the ports found, plus the chosen one if it is not found now. */
  protected readonly portOptions = computed(() => {
    const ports = this.live.ports();
    const chosen = this.port();
    return chosen === '' || ports.includes(chosen) ? ports : [...ports, chosen];
  });

  protected readonly canConnect = computed(() => !this.busy() && this.status().state !== 'Connecting' && this.port() !== '');

  protected readonly portSettingsHint = computed(() =>
    this.connected() ? 'Go to settings to see the port settings' : 'Port, baud rate and the other serial port settings.',
  );

  protected readonly connectHint = computed(() => {
    if (this.port() === '') {
      return 'Open Port Settings and choose a serial port first.';
    }
    if (this.status().state === 'Connecting') {
      return 'Connecting. Please wait.';
    }
    return 'Open the port and ask the device for its mode.';
  });

  // The status has two states only: Connected (the port is open and the device answers), or Disconnected for
  // everything else (not connected yet, connecting, a connection problem, and a device that stopped answering
  // while the port stays open). The port name is not shown; it is in Port Settings.
  protected readonly statusText = computed(() => (this.answering() ? 'CONNECTED' : 'DISCONNECTED'));

  protected readonly statusClass = computed(() => (this.answering() ? 'connected' : 'disconnected'));
  protected readonly statusTitle = computed(() => this.status().message ?? 'The state of the connection to the device.');

  /// <summary>
  /// Creates the panel. The fields start with the saved port settings and follow them when they change.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  constructor() {
    // The panel closes as soon as the connection is made, and cannot be opened until Disconnect.
    effect(() => {
      if (this.connected()) {
        untracked(() => this.open.set(false));
      }
    });
    effect(() => {
      const s = this.live.settings();
      if (s !== null) {
        untracked(() => {
          this.port.set(s.connection.portName);
          this.baud.set(s.connection.baudRate);
          this.dataBits.set(s.connection.dataBits);
          this.parity.set(s.connection.parity);
          this.stopBits.set(s.connection.stopBits);
        });
      }
    });
  }

  /// <summary>Reads the text of a change event.</summary>
  /// <returns>The selected value as text.</returns>
  /// <param name="event">The change event.</param>
  /// <Exceptions>None.</Exceptions>
  protected text(event: Event): string {
    return (event.target as HTMLSelectElement).value;
  }

  /// <summary>Reads the value of a change event as a number.</summary>
  /// <returns>The selected value as a number.</returns>
  /// <param name="event">The change event.</param>
  /// <Exceptions>None.</Exceptions>
  protected number(event: Event): number {
    return Number((event.target as HTMLSelectElement).value);
  }

  /// <summary>Reads the value of a change event.</summary>
  /// <returns>The selected value.</returns>
  /// <param name="event">The change event.</param>
  /// <Exceptions>None.</Exceptions>
  protected value(event: Event): string {
    return this.text(event);
  }

  /// <summary>Remembers the chosen parity.</summary>
  /// <returns>Nothing.</returns>
  /// <param name="event">The change event of the parity drop-down.</param>
  /// <Exceptions>None.</Exceptions>
  protected setParity(event: Event): void {
    this.parity.set(this.text(event) as Parity);
  }

  /// <summary>Remembers the chosen number of stop bits.</summary>
  /// <returns>Nothing.</returns>
  /// <param name="event">The change event of the stop bits drop-down.</param>
  /// <Exceptions>None.</Exceptions>
  protected setStopBits(event: Event): void {
    this.stopBits.set(this.text(event) as StopBits);
  }

  /// <summary>Reads the list of serial ports again.</summary>
  /// <returns>A promise that finishes when the list is updated.</returns>
  /// <Exceptions>None.</Exceptions>
  protected refresh(): Promise<void> {
    return this.live.refreshPorts();
  }

  /// <summary>Explains what a mode button does, or why it is off.</summary>
  /// <returns>The tooltip text.</returns>
  /// <param name="mode">The mode of the button.</param>
  /// <Exceptions>None.</Exceptions>
  protected modeHint(mode: DeviceMode): string {
    if (!this.connected()) {
      return 'Connect to the device first.';
    }
    if (this.deviceMode() === mode) {
      return `The device is in ${mode} mode now.`;
    }
    return mode === 'Simulation' ? 'Make the device use the values that you set instead of its sensors.' : 'Make the device read its real sensors.';
  }

  /// <summary>Connects with the chosen port settings. A failure is shown as a notice.</summary>
  /// <returns>A promise that finishes when the answer arrived.</returns>
  /// <Exceptions>None.</Exceptions>
  protected async connect(): Promise<void> {
    this.busy.set(true);
    const result = await this.live.connect({
      portName: this.port(),
      baudRate: this.baud(),
      dataBits: this.dataBits(),
      parity: this.parity(),
      stopBits: this.stopBits(),
    });
    this.busy.set(false);
    if (!result.ok) {
      this.live.addNotice('Error', result.errors.join(' '));
    }
  }

  /// <summary>Disconnects. A failure is shown as a notice.</summary>
  /// <returns>A promise that finishes when the answer arrived.</returns>
  /// <Exceptions>None.</Exceptions>
  protected async disconnect(): Promise<void> {
    this.busy.set(true);
    const result = await this.live.disconnect();
    this.busy.set(false);
    if (!result.ok) {
      this.live.addNotice('Error', result.errors.join(' '));
    }
  }

  /// <summary>Changes the device mode. A failure is shown as a notice.</summary>
  /// <returns>A promise that finishes when the device confirmed the mode.</returns>
  /// <param name="mode">Runtime or Simulation.</param>
  /// <Exceptions>None.</Exceptions>
  protected async setMode(mode: DeviceMode): Promise<void> {
    this.busy.set(true);
    const result = await this.live.setMode(mode);
    this.busy.set(false);
    if (!result.ok) {
      this.live.addNotice('Error', result.errors.join(' '));
    }
  }
}
