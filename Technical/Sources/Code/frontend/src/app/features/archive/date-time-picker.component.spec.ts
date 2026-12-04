import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { DateTimePickerComponent, displayFormat, fromDisplay, toDisplay } from './date-time-picker.component';

/** What the component asked the fake picker to do. */
const created: { element: HTMLElement; options: Record<string, unknown> }[] = [];
const sets: [string, unknown][] = [];
const dates: string[] = [];
let kept: Date[] = [];
let destroyed = 0;

// Real flatpickr draws a calendar into the page. The fake picker keeps the options and the calls,
// so the test checks what the component asks for.
vi.mock('flatpickr', () => ({
  default: (element: HTMLElement, options: Record<string, unknown>) => {
    created.push({ element, options });
    return {
      get selectedDates() {
        return kept;
      },
      set: (name: string, value: unknown) => sets.push([name, value]),
      setDate: (text: string) => dates.push(text),
      clear: () => dates.push(''),
      destroy: () => destroyed++,
    };
  },
}));

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the date and time picker of the Archive card: the options that it gives to flatpickr,
/// the text that it reports and the way it follows its inputs (FR-DAT-03). flatpickr is replaced by
/// a fake picker, so the test checks what the component asks for.
/// </summary>
/// <remarks>
/// The reported text keeps the form "YYYY-MM-DDTHH:mm" that core/archive-range.ts reads, so the
/// checks of the range (earliest start, no end in the future, end after start) stay where they are.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
describe('DateTimePickerComponent', () => {
  /// <summary>Makes the component with the given inputs and runs the first render.</summary>
  /// <returns>The fixture of the component.</returns>
  /// <param name="inputs">The inputs to set.</param>
  /// <Exceptions>None.</Exceptions>
  async function render(inputs: Record<string, unknown>) {
    const fixture = TestBed.createComponent(DateTimePickerComponent);
    fixture.componentRef.setInput('value', '');
    for (const [name, value] of Object.entries(inputs)) {
      fixture.componentRef.setInput(name, value);
    }
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => {
    created.length = 0;
    sets.length = 0;
    dates.length = 0;
    kept = [];
    destroyed = 0;
  });

  describe('text form', () => {
    it('shows a space between the date and the time and reports a T', () => {
      expect(toDisplay('2026-12-03T10:41')).toBe('2026-12-03 10:41');
      expect(fromDisplay('2026-12-03 10:41')).toBe('2026-12-03T10:41');
      expect(fromDisplay('')).toBe('');
    });
  });

  describe('options', () => {
    it('gives the calendar a 24-hour time, the limits and the value', async () => {
      await render({ value: '2026-12-03T10:41', min: '2026-12-01T00:00', max: '2026-12-04T12:30' });
      expect(created).toHaveLength(1);
      expect(created[0].options).toMatchObject({
        enableTime: true,
        time_24hr: true,
        allowInput: true,
        dateFormat: displayFormat,
        defaultDate: '2026-12-03 10:41',
        minDate: '2026-12-01 00:00',
        maxDate: '2026-12-04 12:30',
      });
    });

    it('leaves out the limits and the value that are empty', async () => {
      await render({});
      expect(created[0].options['defaultDate']).toBeUndefined();
      expect(created[0].options['minDate']).toBeUndefined();
      expect(created[0].options['maxDate']).toBeUndefined();
    });

    it('marks the field as wrong and names it for screen readers', async () => {
      const fixture = await render({ invalid: true, label: 'From' });
      const input = fixture.nativeElement.querySelector('input') as HTMLInputElement;
      expect(input.classList.contains('invalid')).toBe(true);
      expect(input.getAttribute('aria-label')).toBe('From');
    });
  });

  describe('reporting', () => {
    it('reports the chosen date with a T', async () => {
      const fixture = await render({});
      const reported: string[] = [];
      fixture.componentInstance.valueChange.subscribe((text) => reported.push(text));
      const input = fixture.nativeElement.querySelector('input') as HTMLInputElement;
      input.value = '2026-12-03 10:41';
      kept = [new Date(2026, 11, 3, 10, 41)];
      (created[0].options['onChange'] as (selected: Date[]) => void)(kept);
      expect(reported).toEqual(['2026-12-03T10:41']);
    });

    it('reports the typed text when the picker threw the date away', async () => {
      const fixture = await render({});
      const reported: string[] = [];
      fixture.componentInstance.valueChange.subscribe((text) => reported.push(text));
      const input = fixture.nativeElement.querySelector('input') as HTMLInputElement;
      input.value = '2027-01-05 09:00';
      input.dispatchEvent(new Event('input'));
      input.value = '';
      kept = [];
      (created[0].options['onChange'] as (selected: Date[]) => void)(kept);
      expect(reported).toEqual(['2027-01-05T09:00']);
    });
  });

  describe('following the inputs', () => {
    it('moves a new value and a new latest time into the picker', async () => {
      const fixture = await render({ value: '2026-12-03T10:41', min: '2026-12-01T00:00', max: '2026-12-04T12:30' });
      fixture.componentRef.setInput('value', '2026-12-04T08:00');
      fixture.componentRef.setInput('max', '2026-12-04T12:31');
      fixture.detectChanges();
      await fixture.whenStable();
      expect(dates).toContain('2026-12-04 08:00');
      expect(sets).toEqual([['maxDate', '2026-12-04 12:31']]);
    });

    it('clears the picker when the value becomes empty', async () => {
      const fixture = await render({ value: '2026-12-03T10:41' });
      const input = fixture.nativeElement.querySelector('input') as HTMLInputElement;
      input.value = '2026-12-03 10:41';
      fixture.componentRef.setInput('value', '');
      fixture.detectChanges();
      await fixture.whenStable();
      expect(dates).toContain('');
    });
  });

  describe('cleaning up', () => {
    it('releases the picker when the component is destroyed', async () => {
      const fixture = await render({});
      fixture.destroy();
      expect(destroyed).toBe(1);
    });
  });
});
