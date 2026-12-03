using A1.Monitor.Core.Models;

namespace A1.Monitor.Core.Data;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Stores and reads alarm events (FR-ALM-03, FR-ALM-04).
/// </summary>
//////////////////////////////////////////////////////////////////////////
public interface IAlarmRepository
{
    /// <summary>
    /// Saves an alarm: adds it when it has no Id yet, otherwise updates its row.
    /// </summary>
    /// <returns>A task that finishes when the alarm is stored; a new alarm then has its Id set.</returns>
    /// <param name="alarm">The alarm to store.</param>
    /// <param name="cancellationToken">Cancels the save, used for the short database timeout.</param>
    /// <Exceptions>
    /// Any database exception when the database is not reachable.
    /// </Exceptions>
    Task SaveAsync(AlarmEvent alarm, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the alarms that started in a time range.
    /// </summary>
    /// <returns>Alarms sorted by start time, newest first.</returns>
    /// <param name="fromUtc">Start of the range, in UTC, included.</param>
    /// <param name="toUtc">End of the range, in UTC, included.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <Exceptions>
    /// Any database exception when the database is not reachable.
    /// </Exceptions>
    Task<IReadOnlyList<AlarmEvent>> GetRangeAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks an alarm as acknowledged. The history is kept (FR-ALM-04).
    /// </summary>
    /// <returns>True when the alarm exists; false when there is no alarm with that Id.</returns>
    /// <param name="id">The alarm's Id.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <Exceptions>
    /// Any database exception when the database is not reachable.
    /// </Exceptions>
    Task<bool> AcknowledgeAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends every stored alarm that still has no end time. Called once when the backend starts: the
    /// alarm engine keeps its active alarms in memory only, so an alarm that was active when the
    /// backend stopped (or crashed) would otherwise stay "active" in the history for ever.
    /// </summary>
    /// <returns>How many alarms were ended.</returns>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <Exceptions>
    /// Any database exception when the database is not reachable.
    /// </Exceptions>
    /// <remarks>
    /// The end time is the time of the last stored sample, because that is the last moment that the
    /// backend is known to have been running; it is never earlier than the alarm's start.
    /// </remarks>
    Task<int> CloseOpenAsync(CancellationToken cancellationToken = default);
}
