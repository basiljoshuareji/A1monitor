import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The controls that both live graphs share: the time window choice and the zoom buttons
/// (FR-GRF-03, FR-GRF-05, FR-GRF-06).
/// </summary>
/// <remarks>
/// Pure presentation: the component holds no state and only reports what the user chose. The
/// parent (LiveGraphsComponent) owns the time range and decides what each event does. The buttons
/// that cannot do anything now are disabled and the tooltip says why.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-graph-controls',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="controls" role="group" aria-label="Graph time range">
      <label class="inline" title="How much time the graphs show. The choice is remembered for the next start.">
        Show the last
        <select [value]="windowMinutes()" (change)="changeWindow($event)">
          @for (option of windowOptions(); track option) {
            <option [value]="option" [selected]="option === windowMinutes()">{{ windowLabel(option) }}</option>
          }
        </select>
      </label>
      <span class="spacer"></span>
      <button type="button" (click)="zoomIn.emit()" title="Zoom in: show half of the time range with finer detail. You can also use the mouse wheel or drag the graph." aria-label="Zoom in">+</button>
      <button type="button" (click)="zoomOut.emit()" [disabled]="!zoomed()" [title]="zoomed() ? 'Zoom out: show twice the time range.' : 'The graphs already show the whole window.'" aria-label="Zoom out">&minus;</button>
      <button type="button" (click)="backToLive.emit()" [disabled]="!zoomed()" [title]="zoomed() ? 'Go back to the live window that follows the clock.' : 'The graphs are already live.'">Back to live</button>
    </div>
  `,
  styles: `
    .controls {
      display: flex;
      align-items: center;
      gap: 0.5rem;
      flex-wrap: wrap;
    }
    .spacer {
      flex: 1;
    }
    .inline {
      display: inline-flex;
      align-items: center;
      gap: 0.4rem;
    }
  `,
})
export class GraphControlsComponent {
  /** The chosen window in minutes. */
  readonly windowMinutes = input.required<number>();
  /** The windows that can be chosen, in minutes. */
  readonly windowOptions = input.required<number[]>();
  /** True while the graphs show a zoomed range instead of the live window. */
  readonly zoomed = input.required<boolean>();

  /** The user chose another window; the value is in minutes. */
  readonly windowChange = output<number>();
  /** The user pressed the + button. */
  readonly zoomIn = output<void>();
  /** The user pressed the minus button. */
  readonly zoomOut = output<void>();
  /** The user pressed "Back to live". */
  readonly backToLive = output<void>();

  /// <summary>
  /// Writes a window length for the drop-down.
  /// </summary>
  /// <returns>For example "1 hour" or "6 hours".</returns>
  /// <param name="minutes">The window in minutes.</param>
  /// <Exceptions>None.</Exceptions>
  protected windowLabel(minutes: number): string {
    const hours = minutes / 60;
    return hours === 1 ? '1 hour' : `${hours} hours`;
  }

  /// <summary>
  /// Reports the window that the user chose in the drop-down.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="event">The change event of the drop-down.</param>
  /// <Exceptions>None.</Exceptions>
  protected changeWindow(event: Event): void {
    this.windowChange.emit(Number((event.target as HTMLSelectElement).value));
  }
}
