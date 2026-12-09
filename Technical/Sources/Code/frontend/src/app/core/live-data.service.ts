import { Injectable, computed, inject, signal } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import { ApiService, toApiError } from './api.service';
import {
  AlarmEvent,
  AppSettings,
  ConnectRequest,
  ConnectionStatus,
  DeviceMode,
  Notice,
  NoticeLevel,
  Quantity,
  Sample,
  SettingsLimits,
  ThresholdSettings,
} from './models';
import { SampleBuffer } from './sample-buffer';

/** The result of a user action: done, or a list of friendly messages for the user. */
export type ActionResult = { ok: true } | { ok: false; errors: string[] };

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The one place that holds the UI's live state: connection, settings, newest sample, alarms,
/// notices and the buffer for the graphs. It also owns the SignalR connection.
/// </summary>
/// <remarks>
/// Everything is a signal, so components only read and never poll. On start and after every
/// reconnect it loads the settings and the live state and refills the graph buffer from the
/// archive endpoint (12 hours, stored colours), then continues with the SignalR events (sample,
/// alarm, connectionState, modeChanged, configChanged, error). If the backend is not running the
/// service keeps trying until it is. Alarms and colours come from the backend; nothing here
/// re-checks a limit. User actions are methods that return an ActionResult with friendly messages.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Injectable({ providedIn: 'root' })
export class LiveDataService {
  private readonly api = inject(ApiService);
  private started = false;
  private noticeCounter = 0;

  /** The readings that the live graphs draw (12 hours). */
  readonly buffer = new SampleBuffer();
  /** Changes whenever the buffer changed, so graphs know to redraw. */
  readonly bufferVersion = signal(0);

  readonly connection = signal<ConnectionStatus>({ state: 'Disconnected', mode: 'Unknown', portName: null, message: null, deviceAnswering: true });
  readonly settings = signal<AppSettings | null>(null);
  readonly limits = signal<SettingsLimits | null>(null);
  readonly latest = signal<Sample | null>(null);
  readonly activeAlarms = signal<AlarmEvent[]>([]);
  readonly alarmHistory = signal<AlarmEvent[]>([]);
  readonly notices = signal<Notice[]>([]);
  /** The errors that the user must read: shown as pop-ups at the top right, like alarms, until OK is pressed. */
  readonly popups = computed(() => this.notices().filter((n) => n.level === 'Error'));
  /** The other notices (warnings and information): shown as banners under the top bar. */
  readonly banners = computed(() => this.notices().filter((n) => n.level !== 'Error'));
  readonly ports = signal<string[]>([]);
  readonly databaseAvailable = signal(true);
  /** "online" when the live connection works, "reconnecting" while it is being restored, "offline" when the backend is not reachable. */
  readonly link = signal<'online' | 'reconnecting' | 'offline'>('offline');
  /** The current time in milliseconds, updated every second, so "stale" can be computed. */
  readonly now = signal(Date.now());

  /** True while the port is open but the device does not answer (for example the simulator was disconnected on its side). */
  readonly deviceNotAnswering = computed(() => this.connection().state === 'Connected' && !this.connection().deviceAnswering);

  /** True when no new sample has arrived for three acquisition intervals while connected. */
  readonly stale = computed(() => {
    const sample = this.latest();
    if (sample === null || this.connection().state !== 'Connected') {
      return false;
    }
    const rate = this.settings()?.acquisitionRateSeconds ?? 1;
    return this.now() - Date.parse(sample.timestampUtc) > Math.max(3, 3 * rate) * 1000;
  });

  /** True while at least one value is out of range: the buzzer icon is shown. */
  readonly buzzerOn = computed(() => this.activeAlarms().length > 0);
  /** The alarms that the user has not acknowledged yet: the banner is shown for them. */
  readonly unacknowledged = computed(() => this.activeAlarms().filter((a) => !a.acknowledged));

  /// <summary>
  /// Starts the service: loads everything, then opens the live connection.
  /// </summary>
  /// <returns>Nothing. Safe to call more than once.</returns>
  /// <Exceptions>None; failures are retried and shown as notices.</Exceptions>
  start(): void {
    if (this.started) {
      return;
    }
    this.started = true;
    setInterval(() => this.now.set(Date.now()), 1000);
    void this.connectLoop();
  }

  /// <summary>
  /// Reads the list of serial ports again (the "Refresh" button).
  /// </summary>
  /// <returns>A promise that finishes when the list is updated.</returns>
  /// <Exceptions>None; a failure leaves the old list.</Exceptions>
  async refreshPorts(): Promise<void> {
    try {
      this.ports.set(await this.api.getPorts());
    } catch (error) {
      this.addNotice('Warning', toApiError(error).message);
    }
  }

  /// <summary>Connects to the device.</summary>
  /// <returns>Done, or the friendly messages.</returns>
  /// <param name="request">The port parameters.</param>
  /// <Exceptions>None.</Exceptions>
  connect(request: ConnectRequest): Promise<ActionResult> {
    return this.run(async () => this.connection.set(await this.api.connect(request)));
  }

  /// <summary>Disconnects from the device.</summary>
  /// <returns>Done, or the friendly messages.</returns>
  /// <Exceptions>None.</Exceptions>
  disconnect(): Promise<ActionResult> {
    return this.run(async () => this.connection.set(await this.api.disconnect()));
  }

  /// <summary>Changes the device mode.</summary>
  /// <returns>Done, or the friendly messages.</returns>
  /// <param name="mode">Runtime or Simulation.</param>
  /// <Exceptions>None.</Exceptions>
  setMode(mode: DeviceMode): Promise<ActionResult> {
    return this.run(async () => this.connection.set(await this.api.setMode(mode)));
  }

  /// <summary>Saves new thresholds.</summary>
  /// <returns>Done, or the friendly messages from the backend.</returns>
  /// <param name="temperature">The temperature limits.</param>
  /// <param name="pressure">The pressure limits.</param>
  /// <Exceptions>None.</Exceptions>
  applyThresholds(temperature: ThresholdSettings, pressure: ThresholdSettings): Promise<ActionResult> {
    return this.run(async () => this.settings.set(await this.api.putThresholds(temperature, pressure)));
  }

  /// <summary>Saves a new acquisition rate.</summary>
  /// <returns>Done, or the friendly messages.</returns>
  /// <param name="seconds">The interval in seconds.</param>
  /// <Exceptions>None.</Exceptions>
  applyRate(seconds: number): Promise<ActionResult> {
    return this.run(async () => this.settings.set(await this.api.putRate(seconds)));
  }

  /// <summary>Saves a new window for one live graph; the other graph keeps its window.</summary>
  /// <returns>Done, or the friendly messages.</returns>
  /// <param name="quantity">The graph that changes: temperature or pressure.</param>
  /// <param name="minutes">30, 60 or 180.</param>
  /// <Exceptions>None.</Exceptions>
  applyGraphWindow(quantity: Quantity, minutes: number): Promise<ActionResult> {
    const change = quantity === 'temperature' ? { temperatureWindowMinutes: minutes } : { pressureWindowMinutes: minutes };
    return this.run(async () => this.settings.set(await this.api.putDisplay(change)));
  }

  /// <summary>Restores the default settings.</summary>
  /// <returns>Done, or the friendly messages.</returns>
  /// <Exceptions>None.</Exceptions>
  resetSettings(): Promise<ActionResult> {
    return this.run(async () => this.settings.set(await this.api.resetSettings()));
  }

  /// <summary>Sends manual values to the device (Simulation mode).</summary>
  /// <returns>Done, or the friendly messages.</returns>
  /// <param name="temperature">The temperature in degrees Celsius.</param>
  /// <param name="pressure">The pressure in mbar.</param>
  /// <Exceptions>None.</Exceptions>
  sendSimulation(temperature: number, pressure: number): Promise<ActionResult> {
    return this.run(() => this.api.simulationInput(temperature, pressure));
  }

  /// <summary>Acknowledges an alarm: the banner goes away, the history stays.</summary>
  /// <returns>Done, or the friendly messages.</returns>
  /// <param name="id">The alarm's number.</param>
  /// <Exceptions>None.</Exceptions>
  acknowledge(id: number): Promise<ActionResult> {
    return this.run(async () => {
      await this.api.acknowledgeAlarm(id);
      await this.refreshAlarms();
    });
  }

  /// <summary>
  /// Removes a notice from the notice area.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="id">The notice's number.</param>
  /// <Exceptions>None.</Exceptions>
  dismissNotice(id: number): void {
    this.notices.update((list) => list.filter((n) => n.id !== id));
  }

  /// <summary>
  /// Shows a message to the user. The same text is shown only once; at most four are kept.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="level">How serious the message is.</param>
  /// <param name="message">The friendly message.</param>
  /// <remarks>
  /// Info messages go away by themselves after eight seconds.
  /// </remarks>
  /// <Exceptions>None.</Exceptions>
  addNotice(level: NoticeLevel, message: string): void {
    const id = ++this.noticeCounter;
    this.notices.update((list) => [...list.filter((n) => n.message !== message), { id, level, message }].slice(-4));
    if (level === 'Info' || level ==="Warning") {
      setTimeout(() => this.dismissNotice(id), 5000);
    }
  }

  /// <summary>
  /// Runs a user action and turns a failure into friendly messages instead of an exception.
  /// </summary>
  /// <returns>Done, or the friendly messages.</returns>
  /// <param name="action">The action.</param>
  /// <Exceptions>None.</Exceptions>
  private async run(action: () => Promise<unknown>): Promise<ActionResult> {
    try {
      await action();
      return { ok: true };
    } catch (error) {
      return { ok: false, errors: toApiError(error).errors };
    }
  }

  /// <summary>
  /// Loads everything and opens the live connection; tries again every few seconds until the
  /// backend is reachable.
  /// </summary>
  /// <returns>A promise that finishes when the connection is open.</returns>
  /// <Exceptions>None.</Exceptions>
  private async connectLoop(): Promise<void> {
    for (;;) {
      try {
        await this.loadAll();
        await this.openHub();
        this.link.set('online');
        return;
      } catch {
        this.link.set('offline');
        await new Promise((resolve) => setTimeout(resolve, 3000));
      }
    }
  }

  /// <summary>
  /// Loads the settings, the live state, the ports, the alarms and the graph history.
  /// </summary>
  /// <returns>A promise that finishes when all are loaded.</returns>
  /// <Exceptions>ApiError when the settings or the live state cannot be loaded.</Exceptions>
  private async loadAll(): Promise<void> {
    const response = await this.api.getSettings();
    this.settings.set(response.settings);
    this.limits.set(response.limits);
    if (response.warning) {
      // The settings file was missing or damaged: a banner on every tab until the user dismisses it (FR-CFG-06).
      this.addNotice('Warning', response.warning);
    }

    const live = await this.api.getLiveState();
    this.connection.set(live.connection);
    this.activeAlarms.set(live.activeAlarms);
    this.databaseAvailable.set(live.databaseAvailable);
    this.latest.set(live.latestSample);

    await this.refreshPorts();
    await this.refillBuffer();
    if (live.latestSample !== null) {
      this.addToBuffer(live.latestSample);
    }
    await this.refreshAlarms();
  }

  /// <summary>
  /// Fills the graph buffer with the last 12 hours from the archive, so a page that was just
  /// opened (or reconnected) shows the past, not an empty graph.
  /// </summary>
  /// <returns>A promise that finishes when the buffer is filled.</returns>
  /// <Exceptions>None; a failure (for example the database is down) leaves the buffer empty.</Exceptions>
  private async refillBuffer(): Promise<void> {
    try {
      const to = new Date();
      const from = new Date(to.getTime() - 12 * 60 * 60 * 1000);
      const archive = await this.api.getArchive(from, to, 20000, 'stored');
      this.buffer.clear();
      for (const p of archive.points) {
        this.buffer.push(Date.parse(p.timestampUtc), p.temperatureAvg, p.pressureAvg, p.temperatureInRange, p.pressureInRange, p.simulation);
      }
      this.bufferVersion.update((v) => v + 1);
    } catch (error) {
      this.addNotice('Info', `The stored history could not be loaded, so the graphs start empty. ${toApiError(error).message}`);
    }
  }

  /// <summary>
  /// Reads the active alarms and the last 24 hours of alarm history.
  /// </summary>
  /// <returns>A promise that finishes when both are read.</returns>
  /// <Exceptions>None; a failure leaves the old lists.</Exceptions>
  private async refreshAlarms(): Promise<void> {
    try {
      this.activeAlarms.set(await this.api.getActiveAlarms());
      const to = new Date();
      this.alarmHistory.set(await this.api.getAlarms(new Date(to.getTime() - 24 * 60 * 60 * 1000), to)); // this array has all alarms from last 24 hours
    } catch {
      // The history needs the database; the active list is kept as it was.
    }
  }

  /// <summary>
  /// Adds one sample to the graph buffer and tells the graphs.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="sample">The sample.</param>
  /// <Exceptions>None.</Exceptions>
  private addToBuffer(sample: Sample): void {
    if (this.buffer.push(Date.parse(sample.timestampUtc), sample.temperature, sample.pressure, sample.temperatureInRange, sample.pressureInRange, sample.manualValues)) {
      this.bufferVersion.update((v) => v + 1);
    }
  }

  /// <summary>
  /// Takes a new reading from the backend: it becomes the latest value and a point of the graphs.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="sample">The sample.</param>
  /// <Exceptions>None.</Exceptions>
  onSample(sample: Sample): void {
    this.latest.set(sample);
    this.addToBuffer(sample);
  }

  /// <summary>
  /// Takes a change of the device connection from the backend.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="status">The new connection status.</param>
  /// <remarks>
  /// The newest reading is dropped when the device is disconnected and also when it stops answering (the
  /// port is still open then), so the numbers do not show old values under the status DISCONNECTED. A
  /// connection problem (the device did not answer on connect, or the connection was lost) is shown as an
  /// error pop-up; the same text from a failed button press is shown only once.
  /// </remarks>
  /// <Exceptions>None.</Exceptions>
  onConnectionState(status: ConnectionStatus): void {
    this.connection.set(status);
    if (status.state === 'Disconnected' || !status.deviceAnswering) {
      this.latest.set(null);
    }
    if (status.state === 'Error' && status.message) {
      this.addNotice('Error', status.message);
    }
  }

  /// <summary>
  /// Opens the SignalR connection and subscribes to the events.
  /// </summary>
  /// <returns>A promise that finishes when the connection is open.</returns>
  /// <Exceptions>Any error from SignalR when the connection cannot be opened.</Exceptions>
  private async openHub(): Promise<void> {
    const hub = new signalR.HubConnectionBuilder()
      .withUrl('/hubs/monitor')
      .withAutomaticReconnect([0, 2000, 5000, 10000, 15000])
      .configureLogging(signalR.LogLevel.Warning)
      .build();

    hub.on('sample', (sample: Sample) => this.onSample(sample));
    hub.on('alarm', () => void this.refreshAlarms());
    hub.on('connectionState', (status: ConnectionStatus) => this.onConnectionState(status));
    hub.on('modeChanged', () => undefined);
    hub.on('configChanged', (settings: AppSettings) => this.settings.set(settings));
    hub.on('error', (notice: { level: NoticeLevel; message: string }) => this.addNotice(notice.level, notice.message));
    hub.onreconnecting(() => this.link.set('reconnecting'));
    hub.onreconnected(() => {
      this.link.set('online');
      void this.loadAll();
    });
    hub.onclose(() => {
      this.link.set('offline');
      void this.connectLoop();
    });

    await hub.start();
  }
}
