import { ViewRange } from './zoom';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The date and time arithmetic of the Archive tab: the local date and time fields, the quick
/// ranges (the last 6 and 24 hours), the earliest start (1 December 2026), the latest end (the
/// moment of the check) and keeping a zoomed view inside the chosen range (FR-DAT-03, FR-GRF-06).
/// </summary>
/// <remarks>
/// The user works in the local time of the PC; the database and the backend use UTC, and a Date
/// converts between them. The date and time fields use the text form "YYYY-MM-DDTHH:mm" of the
/// date and time picker (flatpickr; before 04-Dec-2026 the browser's datetime-local input), which is read as local time. Pure logic, no browser calls.
/// </remarks>
//////////////////////////////////////////////////////////////////////////

/** The earliest start that the Archive accepts: 1 December 2026, 00:00, in local time. The backend uses the same date. */
export const earliestStart = new Date(2026, 11, 1, 0, 0, 0);

/** The quick ranges of the Archive tab, as a length in minutes ending now. */
export const quickRanges: { label: string; minutes: number }[] = [
  { label: 'Last 6 hours', minutes: 6 * 60 },
  { label: 'Last 24 hours', minutes: 24 * 60 },
];

/// <summary>
/// Writes a date as the text of a date and time field, in local time, to the minute.
/// </summary>
/// <returns>The text, for example "2026-12-03T10:41".</returns>
/// <param name="date">The date.</param>
/// <Exceptions>None.</Exceptions>
export function toLocalInput(date: Date): string {
  const two = (n: number): string => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${two(date.getMonth() + 1)}-${two(date.getDate())}T${two(date.getHours())}:${two(date.getMinutes())}`;
}

/// <summary>
/// Reads the text of a date and time field as local time.
/// </summary>
/// <returns>The date, or null when the text is empty or not a date and time.</returns>
/// <param name="text">The text of the field.</param>
/// <Exceptions>None.</Exceptions>
export function fromLocalInput(text: string): Date | null {
  if (!/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(:\d{2})?$/.test(text)) {
    return null;
  }
  const date = new Date(text);
  return Number.isNaN(date.getTime()) ? null : date;
}

/// <summary>
/// Checks a chosen range and says what is wrong in plain words.
/// </summary>
/// <returns>One message per problem; empty when the range is fine.</returns>
/// <param name="from">The start, or null when it is missing or not valid.</param>
/// <param name="to">The end, or null when it is missing or not valid.</param>
/// <param name="now">The current moment; the end cannot be later than this.</param>
/// <Exceptions>None.</Exceptions>
export function validateRange(from: Date | null, to: Date | null, now: Date): string[] {
  const errors: string[] = [];
  if (from === null) {
    errors.push('Please enter a valid start date and time.');
  }
  if (to === null) {
    errors.push('Please enter a valid end date and time.');
  }
  if (from !== null && to !== null && to.getTime() <= from.getTime()) {
    errors.push('The end time must be after the start time.');
  }
  if (from !== null && from.getTime() < earliestStart.getTime()) {
    errors.push('The start date cannot be before 1 December 2026.');
  }
  if (to !== null && to.getTime() > now.getTime()) {
    errors.push('The end date and time cannot be in the future.');
  }
  return errors;
}

/// <summary>
/// Keeps a zoomed view inside the range that the user chose: it is never longer than that range,
/// never shorter than the minimum span (unless the range itself is shorter) and never starts
/// before it or ends after it.
/// </summary>
/// <returns>The adjusted view.</returns>
/// <param name="view">The wanted view.</param>
/// <param name="bounds">The range that the user chose.</param>
/// <param name="minimumSpanMs">The shortest view that is allowed.</param>
/// <Exceptions>None.</Exceptions>
export function clampToBounds(view: ViewRange, bounds: ViewRange, minimumSpanMs: number): ViewRange {
  const boundsSpan = bounds.to - bounds.from;
  const span = Math.min(boundsSpan, Math.max(minimumSpanMs, view.to - view.from));
  const from = Math.min(bounds.to - span, Math.max(bounds.from, view.from));
  return { from, to: from + span };
}

/// <summary>
/// Tells whether a view shows the whole range that the user chose.
/// </summary>
/// <returns>True when the view covers the range.</returns>
/// <param name="view">The view.</param>
/// <param name="bounds">The range that the user chose.</param>
/// <Exceptions>None.</Exceptions>
export function isWholeRange(view: ViewRange, bounds: ViewRange): boolean {
  return view.from <= bounds.from && view.to >= bounds.to;
}
