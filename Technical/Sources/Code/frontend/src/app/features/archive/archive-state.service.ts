import { Injectable, signal } from '@angular/core';
import { earliestStart, toLocalInput } from '../../core/archive-range';
import { AppSettings, ArchiveResult, Quantity } from '../../core/models';
import { ViewRange } from '../../core/zoom';

/** Which limits colour the archive graphs. */
export type ThresholdChoice = 'stored' | 'current';

/** What one archive graph showed when the Archive tab was left, so it comes back as it was. */
export interface ArchiveGraphMemory {
  /** The chosen range that the view belongs to. */
  bounds: ViewRange;
  /** The part of the chosen range that the graph showed. */
  view: ViewRange;
  /** The last answer of the backend, or null when none had arrived. */
  result: ArchiveResult | null;
  /** The view that the answer was loaded for, or null when no answer had arrived. */
  loadedFor: ViewRange | null;
  /** The limit choice that the answer was loaded with. */
  loadedThresholds: ThresholdChoice;
  /** The saved settings when the answer was loaded (the colours depend on them with the current limits). */
  loadedSettings: AppSettings | null;
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// What the parts of the Archive tab share: the range that the user chose, the choice of limits,
/// the text of the two date and time fields, the messages, and what each graph showed (FR-DAT-03, FR-DAT-04).
/// </summary>
/// <remarks>
/// The Archive panel writes here and the two graph components read from here, so a graph never
/// has to know the panel. It is provided by the root, so it lives as long as the page: the Archive
/// tab is removed from the page when the user opens another tab, and when the user comes back the
/// range, the limit choice, each graph's zoom and its last answer are shown again without a new
/// query. Every graph keeps its own zoom; the chosen range is only the outer limit of that zoom.
/// Choosing a range makes a new range object even when the times are the same, so the graphs
/// notice that the user asked again.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
@Injectable({ providedIn: 'root' })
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

  /** What each graph showed when the tab was left. */
  private readonly graphs = new Map<Quantity, ArchiveGraphMemory>();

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

  /// <summary>
  /// Keeps what a graph showed, when the Archive tab is left.
  /// </summary>
  /// <returns>Nothing.</returns>
  /// <param name="quantity">Which graph.</param>
  /// <param name="memory">What it showed.</param>
  /// <Exceptions>None.</Exceptions>
  remember(quantity: Quantity, memory: ArchiveGraphMemory): void {
    this.graphs.set(quantity, memory);
  }

  /// <summary>
  /// Gives what a graph showed when the Archive tab was last left.
  /// </summary>
  /// <returns>The kept state, or null when the graph was never shown.</returns>
  /// <param name="quantity">Which graph.</param>
  /// <Exceptions>None.</Exceptions>
  recall(quantity: Quantity): ArchiveGraphMemory | null {
    return this.graphs.get(quantity) ?? null;
  }
}
