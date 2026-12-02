using A1.Monitor.Core.Alarms;
using A1.Monitor.Core.Data;
using A1.Monitor.Core.Errors;
using A1.Monitor.Core.Models;

namespace A1.Monitor.Infrastructure.Services;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Reads alarms and acknowledges them for the API (FR-ALM-03, FR-ALM-04).
/// </summary>
/// <remarks>
/// Acknowledging keeps the history: the row stays, only its flag changes.
/// A new alarm starts unacknowledged and shows again.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class AlarmService
{
    private readonly IAlarmRepository _alarms;
    private readonly AlarmEngine _engine;
    private readonly LiveState _liveState;

    /// <summary>
    /// Creates the service.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="alarms">Where alarms are stored.</param>
    /// <param name="engine">The alarm engine that holds the active alarms.</param>
    /// <param name="liveState">The live state that pages read.</param>
    /// <Exceptions>
    /// ArgumentNullException when an argument is null.
    /// </Exceptions>
    public AlarmService(IAlarmRepository alarms, AlarmEngine engine, LiveState liveState)
    {
        ArgumentNullException.ThrowIfNull(alarms);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(liveState);
        _alarms = alarms;
        _engine = engine;
        _liveState = liveState;
    }

    /// <summary>
    /// Gives the alarms that are active now.
    /// </summary>
    /// <returns>A snapshot, oldest first.</returns>
    /// <Exceptions>None.</Exceptions>
    public IReadOnlyList<AlarmEvent> GetActive() => _engine.ActiveAlarms;

    /// <summary>
    /// Reads the alarm history for a time range.
    /// </summary>
    /// <returns>Alarms that started in the range, newest first.</returns>
    /// <param name="fromUtc">Start of the range, in UTC.</param>
    /// <param name="toUtc">End of the range, in UTC.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <Exceptions>
    /// RequestValidationException when the end is not after the start. Database exceptions when the database is not reachable.
    /// </Exceptions>
    public Task<IReadOnlyList<AlarmEvent>> GetRangeAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        if (toUtc <= fromUtc)
        {
            throw new RequestValidationException("The end time must be after the start time.");
        }

        return _alarms.GetRangeAsync(fromUtc, toUtc, cancellationToken);
    }

    /// <summary>
    /// Acknowledges one alarm.
    /// </summary>
    /// <returns>True when the alarm exists; false when there is no alarm with that Id.</returns>
    /// <param name="id">The alarm's Id.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <Exceptions>
    /// Database exceptions when the database is not reachable.
    /// </Exceptions>
    public async Task<bool> AcknowledgeAsync(long id, CancellationToken cancellationToken = default)
    {
        var found = await _alarms.AcknowledgeAsync(id, cancellationToken);
        if (found)
        {
            _engine.MarkAcknowledged(id);
            _liveState.SetAlarms(_engine.ActiveAlarms);
        }

        return found;
    }
}
