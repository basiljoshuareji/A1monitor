import flatpickr from 'flatpickr';
import type { Instance } from 'flatpickr/dist/types/instance';
import { ChangeDetectionStrategy, Component, ElementRef, OnDestroy, afterNextRender, effect, input, output, viewChild } from '@angular/core';

/** The format that flatpickr shows and reads: year-month-day and 24-hour time, in local time. */
export const displayFormat = 'Y-m-d H:i';

/// <summary>
/// Turns the text of the Archive fields ("YYYY-MM-DDTHH:mm") into the text that the picker shows.
/// </summary>
/// <returns>The text with a space between the date and the time, for example "2026-12-03 10:41".</returns>
/// <param name="text">The text of the field, or an empty text.</param>
/// <Exceptions>None.</Exceptions>
export function toDisplay(text: string): string {
  return text.replace('T', ' ');
}

/// <summary>
/// Turns the text that the picker shows back into the text of the Archive fields.
/// </summary>
/// <returns>The text with a "T" between the date and the time, for example "2026-12-03T10:41".</returns>
/// <param name="display">The text of the picker.</param>
/// <Exceptions>None.</Exceptions>
export function fromDisplay(display: string): string {
  return display.trim().replace(' ', 'T');
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A date and time field with a calendar and a time picker, the same in every browser. It wraps
/// the flatpickr library (FR-DAT-03).
/// </summary>
/// <remarks>
/// The component speaks the text form "YYYY-MM-DDTHH:mm" in local time that core/archive-range.ts
/// reads and writes, so the parent keeps all its checks. The smallest and the largest date and
/// time are given to the calendar, which greys out the days that cannot be chosen; the largest
/// follows the clock. The user can also type a date. flatpickr throws away a typed date that is
/// outside the limits, so the component remembers what was typed and reports that text, and the
/// parent can say in plain words what is wrong. The picker is released when the component is
/// destroyed.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Component({
  selector: 'app-date-time-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<input #field type="text" autocomplete="off" placeholder="YYYY-MM-DD HH:mm" [class.invalid]="invalid()" [attr.aria-label]="label()" />`,
  styles: `
    :host {
      display: block;
      min-width: 0;
    }
    input {
      width: 100%;
    }
  `,
})
export class DateTimePickerComponent implements OnDestroy {
  /** The text of the field, "YYYY-MM-DDTHH:mm" in local time, or an empty text. */
  readonly value = input.required<string>();
  /** The earliest date and time that can be chosen, in the same form. */
  readonly min = input<string>('');
  /** The latest date and time that can be chosen, in the same form. */
  readonly max = input<string>('');
  /** True when the field is marked as wrong. */
  readonly invalid = input(false);
  /** The name of the field for screen readers. */
  readonly label = input('Date and time');
  /** The new text after the user chose or typed a date, "YYYY-MM-DDTHH:mm" or the typed text. */
  readonly valueChange = output<string>();

  private readonly field = viewChild.required<ElementRef<HTMLInputElement>>('field');
  private picker: Instance | null = null;
  private typed = '';
  private appliedMin = '';
  private appliedMax = '';
  private restoreTimer: ReturnType<typeof setTimeout> | null = null;
  private readonly onTyping = (): void => {
    this.typed = this.field().nativeElement.value;
  };

  /// <summary>
  /// Creates the component. The picker is made after the first render and follows the inputs.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  constructor() {
    afterNextRender(() => this.createPicker());
    effect(() => {
      // Reading the inputs makes the effect run again when any of them changes.
      this.min();
      this.max();
      this.value();
      this.follow();
    });
  }

  /// <summary>
  /// Releases the picker and the timer.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  ngOnDestroy(): void {
    if (this.restoreTimer !== null) {
      clearTimeout(this.restoreTimer);
    }
    this.field().nativeElement.removeEventListener('input', this.onTyping);
    this.picker?.destroy();
    this.picker = null;
  }

  /// <summary>
  /// Makes the picker on the input field, with the limits and the value that the inputs have now.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  private createPicker(): void {
    const element = this.field().nativeElement;
    this.appliedMin = this.min();
    this.appliedMax = this.max();
    this.picker = flatpickr(element, {
      enableTime: true,
      time_24hr: true,
      allowInput: true,
      disableMobile: true,
      dateFormat: displayFormat,
      defaultDate: this.value() === '' ? undefined : toDisplay(this.value()),
      minDate: this.appliedMin === '' ? undefined : toDisplay(this.appliedMin),
      maxDate: this.appliedMax === '' ? undefined : toDisplay(this.appliedMax),
      onChange: (selected) => this.report(selected.length > 0),
    });
    element.addEventListener('input', this.onTyping);
  }

  /// <summary>
  /// Tells the parent what the user chose or typed. When flatpickr threw the typed date away (it
  /// was outside the limits) the typed text is reported instead, so the parent can answer in words.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="accepted">True when flatpickr kept a date.</param>
  /// <Exceptions>None.</Exceptions>
  private report(accepted: boolean): void {
    const text = fromDisplay(accepted ? this.field().nativeElement.value : this.typed);
    this.valueChange.emit(text);
    // The parent may keep the same text, which does not run the effect; put the text back then.
    this.restoreTimer = setTimeout(() => this.follow(), 0);
  }

  /// <summary>
  /// Moves the limits and the value of the inputs into the picker. The limits are not changed while
  /// the user is in the field, because that would overwrite a text that is being typed.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <Exceptions>None.</Exceptions>
  private follow(): void {
    const picker = this.picker;
    if (picker === null) {
      return;
    }
    const element = this.field().nativeElement;
    if (document.activeElement !== element) {
      if (this.min() !== this.appliedMin) {
        this.appliedMin = this.min();
        picker.set('minDate', this.appliedMin === '' ? undefined : toDisplay(this.appliedMin));
      }
      if (this.max() !== this.appliedMax) {
        this.appliedMax = this.max();
        picker.set('maxDate', this.appliedMax === '' ? undefined : toDisplay(this.appliedMax));
      }
    }
    const value = this.value();
    if (fromDisplay(element.value) !== value) {
      if (value === '') {
        picker.clear(false);
      } else {
        picker.setDate(toDisplay(value), false);
        if (picker.selectedDates.length === 0) {
          // A typed text outside the limits: keep showing it so that the user sees what was typed.
          element.value = toDisplay(value);
        }
      }
    }
  }
}
