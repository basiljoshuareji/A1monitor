import { Injectable, signal } from '@angular/core';
import { earliestStart, toLocalInput } from '../../core/archive-range';
import { ViewRange } from '../../core/zoom';

/** Which limits colour the archive graphs. */
export type ThresholdChoice = 'stored' | 'current';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// What the parts of the Archive tab share: the range that the user chose, the choice of limits,
/// the text of the two date and time fields and the messages (FR-DAT-03, FR-DAT-04).
/// </summary>
/// <remarks>
/// The Archive panel writes here and the two graph components read from here, so a graph never
/// has to know the panel. It is provided by ArchiveComponent, not by the root, so the state belongs
/// to the tab and starts fresh when the tab is opened. Every graph keeps its own zoom; the chosen
/// range is only the outer limit of that zoom. Choosing a range makes a new range object even when
/// the times are the same, so the graphs notice that the user asked again.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Injectable()
export class ArchiveStateService {
  /** The text of the "From" field, in local time. */
  readonly fromText = signal('');
  /** The text of the "To" field, in local time. */
  readonly toText = signal('');
  /** Whether the colours use the limits at the time of storing or the current limits. */
  readonly thresholds = signal<ThresholdChoice>('stored');
  /** The range that the user chose, or null before the first choice. */
  readonly bounds = signal<ViewRange | null>(null);
  /** Plain-word messages about the typed range. */
  readonly rangeErrors = signal<string[]>([]);
  /** Plain-word messages from the backend (a refused range, a database that is not available). */
  readonly serverErrors = signal<string[]>([]);

  /// <summary>
  /// Chooses a range: fills the two fields, clears the messages and tells the graphs to show it.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="from">The start of the range.</param>
  /// <param name="to">The end of the range.</param>
  /// <Exceptions>None.</Exceptions>
  choose(from: Date, to: Date): void {
    this.fromText.set(toLocalInput(from));
    this.toText.set(toLocalInput(to));
    this.rangeErrors.set([]);
    this.serverErrors.set([]);
    this.bounds.set({ from: from.getTime(), to: to.getTime() });
  }

  /// <summary>
  /// Chooses the last minutes up to now.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="minutes">The length of the range in minutes.</param>
  /// <Exceptions>None.</Exceptions>
  chooseLast(minutes: number): void {
    const now = new Date();
    const start = Math.max(now.getTime() - minutes * 60_000, earliestStart.getTime());
    this.choose(new Date(start), now);
  }
}
