//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Writes the length of a live graph window in words, for the drop-downs.
/// </summary>
/// <remarks>
/// Shared by the "Show the last" control on the Live tab and the graph window choices on
/// the Settings tab, so both say the same. Pure logic.
/// </remarks>
//////////////////////////////////////////////////////////////////////////

/// <summary>
/// Writes a window length.
/// </summary>
/// <returns>For example "30 minutes", "1 hour" or "3 hours".</returns>
/// <param name="minutes">The window in minutes.</param>
/// <Exceptions>None.</Exceptions>
export function windowLabel(minutes: number): string {
  if (minutes < 60) {
    return `${minutes} minutes`;
  }
  const hours = minutes / 60;
  return hours === 1 ? '1 hour' : `${hours} hours`;
}
