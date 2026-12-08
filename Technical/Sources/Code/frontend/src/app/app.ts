import { ChangeDetectionStrategy, Component, computed, inject, linkedSignal, signal } from '@angular/core';
import { describeAlarm } from './core/alarm-text';
import { LiveDataService } from './core/live-data.service';
import { AlarmPanelComponent } from './features/alarm-panel/alarm-panel.component';
import { ArchiveComponent } from './features/archive/archive.component';
import { ConnectionPanelComponent } from './features/connection-panel/connection-panel.component';
import { CurrentValuesComponent } from './features/current-values/current-values.component';
import { LiveGraphsComponent } from './features/live-graphs/live-graphs.component';
import { SettingsViewComponent } from './features/settings-view/settings-view.component';
import { SimulationPanelComponent } from './features/simulation-panel/simulation-panel.component';
import { ThresholdPanelComponent } from './features/threshold-panel/threshold-panel.component';
import { BuzzerIconComponent } from './shared/buzzer-icon.component';

type Tab = 'live' | 'archive' | 'settings';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The application shell: the top bar with the connection controls, the notices, the alarm
/// pop-ups (and, in the same place and in amber, the pop-up for a device that does not answer) and the tabs Live, Archive and Settings (NFR-USE-03).
/// </summary>
/// <remarks>
/// Layout: connection, mode and status at the top, the live graphs in the centre, current values, limits
/// and alarms beside them. While the device is in Simulation mode the simulation input card is
/// the first card beside the graphs, above the current values (there is no Simulation tab). An alarm shows as a pop-up box at the top right, over the page, on
/// every tab while the alarm is active and the user has not pressed OK; the page itself never
/// moves. A banner tells the user when the live link to the backend is down. Notices
/// (for example "the database is not available") can be dismissed. The shell starts the
/// LiveDataService, which loads the saved settings, so the previous session comes back
/// (NFR-USE-01). Green and red are used only for in range and out of range.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-root',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ConnectionPanelComponent,
    LiveGraphsComponent,
    CurrentValuesComponent,
    ThresholdPanelComponent,
    AlarmPanelComponent,
    ArchiveComponent,
    SimulationPanelComponent,
    SettingsViewComponent,
    BuzzerIconComponent,
  ],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App {
  private readonly live = inject(LiveDataService);

  // The tabs are not routes. A signal in the shell component holds the current tab, and the template draws the matching view
  protected readonly tab = signal<Tab>('live'); // default tab is live.
  protected readonly tabs: { id: Tab; label: string; hint: string }[] = [
    { id: 'live', label: 'Live', hint: 'Live graphs, current values, limits and alarms. In Simulation mode the simulation input is here too.' },
    { id: 'archive', label: 'Archive', hint: 'Stored readings of a date and time range, as graphs.' },
    { id: 'settings', label: 'Settings', hint: 'Graph windows, port settings and reset to defaults.' },
  ];

  protected readonly link = this.live.link;
  protected readonly banners = this.live.banners;
  protected readonly popups = this.live.popups;
  protected readonly unacknowledged = this.live.unacknowledged;
  /** True after the user pressed OK on the "device not answering" pop-up; it is reset when the device answers again, so the next time shows it again. */
  private readonly deviceMessageHidden = linkedSignal<boolean, boolean>({ source: this.live.deviceNotAnswering, computation: () => false });
  /** True while the pop-up for a device that does not answer shows. */
  protected readonly showDeviceMessage = computed(() => this.live.deviceNotAnswering() && !this.deviceMessageHidden());
  /** True while the device is connected and in Simulation mode, so the simulation input card shows. */
  protected readonly simulating = computed(() => this.live.connection().state === 'Connected' && this.live.connection().mode === 'Simulation');

  /// <summary>
  /// Creates the shell and starts the live data service.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  constructor() {
    this.live.start();
  }

  /// <summary>Describes an alarm with its cause for the pop-up.</summary>
  /// <returns>The cause in plain words.</returns>
  /// <param name="alarm">The alarm.</param>
  /// <Exceptions>None.</Exceptions>
  protected describe(alarm: Parameters<typeof describeAlarm>[0]): string {
    return describeAlarm(alarm);
  }

  /// <summary>Acknowledges an alarm when the user presses OK in its pop-up. A failure is shown as a notice.</summary>
  /// <returns>A promise that finishes when the answer arrived.</returns>
  /// <param name="id">The alarm's number.</param>
  /// <Exceptions>None.</Exceptions>
  protected async acknowledge(id: number): Promise<void> {
    const result = await this.live.acknowledge(id);
    if (!result.ok) {
      this.live.addNotice('Warning', result.errors.join(' '));
    }
  }

  /// <summary>Hides the "device not answering" pop-up when the user presses OK. It goes away by itself when the device answers again.</summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  protected hideDeviceMessage(): void {
    this.deviceMessageHidden.set(true);
  }

  /// <summary>Removes a notice.</summary>
  /// <returns>Nothing.</returns>
  /// <param name="id">The notice's number.</param>
  /// <Exceptions>None.</Exceptions>
  protected dismiss(id: number): void {
    this.live.dismissNotice(id);
  }
}
