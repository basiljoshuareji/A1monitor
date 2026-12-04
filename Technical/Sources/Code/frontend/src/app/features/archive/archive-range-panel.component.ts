import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { earliestStart, fromLocalInput, quickRanges, toLocalInput, validateRange } from '../../core/archive-range';
import { LiveDataService } from '../../core/live-data.service';
import { ArchiveStateService, ThresholdChoice } from './archive-state.service';
import { DateTimePickerComponent } from './date-time-picker.component';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The "Archive" card: the user picks the date and time range and whether the colours use the
/// limits at the time of storing or the current limits (FR-DAT-03, FR-DAT-04).
/// </summary>
/// <remarks>
/// The user works in the local time of the PC; the backend gets UTC. Quick buttons choose the last
/// 6 or 24 hours. From, To and Show are in three rows. The "To" field never keeps a time that is later than the current moment: such an entry is replaced by the current time at once. A range that is wrong (a missing time, an
/// end that is not after the start, a start before 1 December 2026, an end later than the current moment) is reported in plain words and nothing is asked for. The card only writes to
/// ArchiveStateService; the two graph cards ask the backend. The messages from the backend (a
/// refused range, a database that is not available) are shown here.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-archive-range-panel',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DateTimePickerComponent],
  template: `
    <section class="card" aria-label="Archive range">
      <h2>Archive</h2>
      <p class="muted">Choose a date and time range to see the stored readings.</p>
      <div class="row field">
        <label title="The start of the range, in your local time. It cannot be before 1 December 2026."
          >From
          <app-date-time-picker label="From" [min]="earliest" [max]="latest()" [value]="state.fromText()" (valueChange)="state.fromText.set(read($event))" [invalid]="state.rangeErrors().length > 0" />
        </label>
      </div>
      <div class="row field">
        <label title="The end of the range, in your local time. It cannot be later than the current moment."
          >To
          <app-date-time-picker label="To" [min]="earliest" [max]="latest()" [value]="state.toText()" (valueChange)="state.toText.set(readEnd($event))" [invalid]="state.rangeErrors().length > 0" />
        </label>
      </div>
      <div class="row">
        <button type="button" class="primary" (click)="show()" title="Show the stored readings of this range.">Show</button>
      </div>
      <div class="row" role="group" aria-label="Quick ranges">
        @for (quick of quickRanges; track quick.minutes) {
          <button type="button" (click)="state.chooseLast(quick.minutes)" [title]="'Show the ' + quick.label.toLowerCase() + ' up to now.'">{{ quick.label }}</button>
        }
      </div>
      <fieldset class="row choice">
        <legend>Colour the graphs with</legend>
        <label title="Use the limits that were active when each reading was stored. Later changes of the limits do not change old colours.">
          <input type="radio" name="thresholds" value="stored" [checked]="state.thresholds() === 'stored'" (change)="choose('stored')" />
          the limits at the time of storing
        </label>
        <label title="Use the limits that are set now for all readings in the range. You can change them in the Limits card below.">
          <input type="radio" name="thresholds" value="current" [checked]="state.thresholds() === 'current'" (change)="choose('current')" />
          the current limits
        </label>
      </fieldset>
      @for (e of state.rangeErrors(); track e) {
        <p class="field-error" role="alert">{{ e }}</p>
      }
      @for (e of state.serverErrors(); track e) {
        <p class="field-error" role="alert">{{ e }}</p>
      }
    </section>
  `,
  styles: `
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
    .field label {
      flex: 1;
      display: grid;
      grid-template-columns: 3rem minmax(0, 1fr);
    }
    .choice {
      border: none;
      padding: 0;
    }
    .choice legend {
      padding: 0;
      margin-bottom: 0.3rem;
    }
  `,
})
export class ArchiveRangePanelComponent {
  protected readonly state = inject(ArchiveStateService);
  protected readonly quickRanges = quickRanges;

  /** The earliest date that the fields accept, as the text of a date and time field. */
  protected readonly earliest = toLocalInput(earliestStart);

  private readonly live = inject(LiveDataService);
  /** The latest date and time that the fields accept: the current moment (it follows the clock), as the text of a date and time field. */
  protected readonly latest = computed(() => toLocalInput(new Date(this.live.now())));

  /// <summary>
  /// Takes the text that a date picker reports and clears the old messages.
  /// </summary>
  /// <returns>The text of the field.</returns>
  /// <param name="text">The text from the picker, "YYYY-MM-DDTHH:mm" or what the user typed.</param>
  /// <Exceptions>None.</Exceptions>
  protected read(text: string): string {
    this.state.rangeErrors.set([]);
    this.state.serverErrors.set([]);
    return text;
  }

  /// <summary>
  /// Takes the text of the "To" field. An end that is later than the current moment is not kept: the
  /// field goes back to the current time at once and a message says so.
  /// </summary>
  /// <returns>The text of the field, or the current time when the typed end was in the future.</returns>
  /// <param name="typed">The text from the "To" picker.</param>
  /// <Exceptions>None.</Exceptions>
  protected readEnd(typed: string): string {
    const text = this.read(typed);
    const end = fromLocalInput(text);
    if (end !== null && end.getTime() > Date.now()) {
      this.state.rangeErrors.set(['The end date and time cannot be in the future. It was set to the current time.']);
      return toLocalInput(new Date());
    }
    return text;
  }

  /// <summary>
  /// Shows the range that is typed in the two fields. A wrong range is reported in plain words and
  /// nothing is asked for.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  protected show(): void {
    const from = fromLocalInput(this.state.fromText());
    const to = fromLocalInput(this.state.toText());
    const errors = validateRange(from, to, new Date());
    this.state.rangeErrors.set(errors);
    if (errors.length === 0 && from !== null && to !== null) {
      this.state.choose(from, to);
    }
  }

  /// <summary>
  /// Chooses whether the colours use the limits at the time of storing or the current limits.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="choice">The user's choice.</param>
  /// <Exceptions>None.</Exceptions>
  protected choose(choice: ThresholdChoice): void {
    this.state.thresholds.set(choice);
  }
}
