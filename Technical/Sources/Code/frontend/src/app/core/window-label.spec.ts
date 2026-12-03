import { windowLabel } from './window-label';

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the words that describe a live graph window.
/// </summary>
//////////////////////////////////////////////////////////////////////////
describe('windowLabel', () => {
  it('writes minutes below one hour', () => {
    expect(windowLabel(30)).toBe('30 minutes');
  });

  it('writes one hour in the singular', () => {
    expect(windowLabel(60)).toBe('1 hour');
  });

  it('writes several hours in the plural', () => {
    expect(windowLabel(180)).toBe('3 hours');
  });
});
