using A1.Monitor.Core.Models;

namespace A1.Monitor.Infrastructure.Services;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// What a page needs to show straight after it loads: the newest sample, the
/// active alarms and whether the database is reachable.
/// </summary>
/// <remarks>
/// Written by the acquisition loop, read by the API. Thread-safe. The values
/// are cleared on disconnect so the screen never shows a stale reading.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class LiveState
{
    private readonly object _lock = new();
    private Sample? _latest;
    private IReadOnlyList<AlarmEvent> _alarms = Array.Empty<AlarmEvent>();
    private bool _databaseAvailable = true;

    /// <summary>
    /// Takes a consistent copy of the state.
    /// </summary>
    /// <returns>The newest sample (or null), the active alarms and the database flag.</returns>
    /// <Exceptions>None.</Exceptions>
    public LiveSnapshot Snapshot()
    {
        lock (_lock)
        {
            return new LiveSnapshot(_latest, _alarms, _databaseAvailable);
        }
    }

    /// <summary>
    /// Stores the newest sample and the alarms that are active after it.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="sample">The newest sample.</param>
    /// <param name="activeAlarms">A snapshot of the active alarms.</param>
    /// <Exceptions>None.</Exceptions>
    public void Update(Sample sample, IReadOnlyList<AlarmEvent> activeAlarms)
    {
        lock (_lock)
        {
            _latest = sample;
            _alarms = activeAlarms;
        }
    }

    /// <summary>
    /// Replaces the active alarms only, for example after an acknowledgement.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="activeAlarms">A snapshot of the active alarms.</param>
    /// <Exceptions>None.</Exceptions>
    public void SetAlarms(IReadOnlyList<AlarmEvent> activeAlarms)
    {
        lock (_lock)
        {
            _alarms = activeAlarms;
        }
    }

    /// <summary>
    /// Records whether the database can be reached.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="available">True when the last database call worked.</param>
    /// <Exceptions>None.</Exceptions>
    public void SetDatabaseAvailable(bool available)
    {
        lock (_lock)
        {
            _databaseAvailable = available;
        }
    }

    /// <summary>
    /// Forgets the newest sample and the alarms, after a disconnect.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    public void Clear()
    {
        lock (_lock)
        {
            _latest = null;
            _alarms = Array.Empty<AlarmEvent>();
        }
    }
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A copy of the live state at one moment.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public sealed record LiveSnapshot(Sample? LatestSample, IReadOnlyList<AlarmEvent> ActiveAlarms, bool DatabaseAvailable);
