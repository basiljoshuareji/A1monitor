import { clampToBounds, earliestStart, fromLocalInput, isWholeRange, quickRanges, toLocalInput, validateRange } from './archive-range';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the date and time fields of the Archive tab and for keeping a zoomed view inside the
/// chosen range (FR-DAT-03, FR-GRF-06).
/// </summary>
//////////////////////////////////////////////////////////////////////////
describe('archive range', () => {
  describe('local date and time fields', () => {
    it('writes a date in local time, to the minute', () => {
      expect(toLocalInput(new Date(2026, 11, 3, 10, 41, 59))).toBe('2026-12-03T10:41');
    });

    it('reads the text back as local time', () => {
      const date = fromLocalInput('2026-12-03T10:41');

      expect(date).not.toBeNull();
      expect(date?.getHours()).toBe(10);
      expect(date?.getMinutes()).toBe(41);
      expect(date?.getDate()).toBe(3);
    });

    it('accepts seconds', () => {
      expect(fromLocalInput('2026-12-03T10:41:30')?.getSeconds()).toBe(30);
    });

    it('refuses an empty or a wrong text', () => {
      expect(fromLocalInput('')).toBeNull();
      expect(fromLocalInput('tomorrow')).toBeNull();
      expect(fromLocalInput('2026-13-45T99:99')).toBeNull();
    });
  });

  describe('validateRange', () => {
    const early = new Date(2026, 11, 3, 9, 0);
    const late = new Date(2026, 11, 3, 10, 0);
    const now = new Date(2026, 11, 3, 12, 0);

    it('accepts a range that ends after it starts', () => {
      expect(validateRange(early, late, now)).toEqual([]);
    });

    it('refuses an end that is not after the start', () => {
      expect(validateRange(late, early, now)).toEqual(['The end time must be after the start time.']);
      expect(validateRange(early, early, now)).toEqual(['The end time must be after the start time.']);
    });

    it('says which field is missing', () => {
      expect(validateRange(null, late, now)).toEqual(['Please enter a valid start date and time.']);
      expect(validateRange(early, null, now)).toEqual(['Please enter a valid end date and time.']);
    });

    it('refuses a start before 1 December 2026', () => {
      const before = new Date(2026, 10, 30, 23, 59);

      expect(validateRange(before, late, now)).toEqual(['The start date cannot be before 1 December 2026.']);
    });

    it('accepts a start exactly at 1 December 2026, 00:00', () => {
      expect(earliestStart.getTime()).toBe(new Date(2026, 11, 1, 0, 0).getTime());
      expect(validateRange(earliestStart, late, now)).toEqual([]);
    });

    it('refuses an end that is later than the current moment', () => {
      expect(validateRange(late, new Date(2026, 11, 3, 12, 1), now)).toEqual(['The end date and time cannot be in the future.']);
      expect(validateRange(late, new Date(2026, 11, 4, 9, 0), now)).toEqual(['The end date and time cannot be in the future.']);
    });

    it('accepts an end exactly at the current moment', () => {
      expect(validateRange(late, now, now)).toEqual([]);
    });
  });

  describe('quickRanges', () => {
    it('offers the last 6 hours and the last 24 hours, and no last hour', () => {
      expect(quickRanges.map((q) => q.minutes)).toEqual([6 * 60, 24 * 60]);
    });
  });

  describe('clampToBounds', () => {
    const bounds = { from: 1000, to: 11000 };

    it('leaves a view that is inside the range as it is', () => {
      expect(clampToBounds({ from: 2000, to: 6000 }, bounds, 500)).toEqual({ from: 2000, to: 6000 });
    });

    it('moves a view that starts too early to the start of the range', () => {
      expect(clampToBounds({ from: 0, to: 4000 }, bounds, 500)).toEqual({ from: 1000, to: 5000 });
    });

    it('moves a view that ends too late to the end of the range', () => {
      expect(clampToBounds({ from: 9000, to: 13000 }, bounds, 500)).toEqual({ from: 7000, to: 11000 });
    });

    it('never makes the view longer than the range', () => {
      expect(clampToBounds({ from: -5000, to: 20000 }, bounds, 500)).toEqual(bounds);
    });

    it('never makes the view shorter than the minimum span', () => {
      const view = clampToBounds({ from: 5000, to: 5100 }, bounds, 500);

      expect(view.to - view.from).toBe(500);
    });

    it('uses the whole range when the range is shorter than the minimum span', () => {
      expect(clampToBounds({ from: 1000, to: 1200 }, { from: 1000, to: 1300 }, 500)).toEqual({ from: 1000, to: 1300 });
    });
  });

  describe('isWholeRange', () => {
    it('is true for the chosen range and false for a part of it', () => {
      expect(isWholeRange({ from: 1000, to: 11000 }, { from: 1000, to: 11000 })).toBe(true);
      expect(isWholeRange({ from: 2000, to: 11000 }, { from: 1000, to: 11000 })).toBe(false);
    });
  });
});
