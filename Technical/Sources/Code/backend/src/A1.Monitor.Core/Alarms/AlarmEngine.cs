using A1.Monitor.Core.Models;

namespace A1.Monitor.Core.Alarms;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Decides when alarms start and end. Pure logic with no I/O.
/// </summary>
/// <remarks>
/// Alarms are decided in the backend only, from the values received over the
/// serial port and the thresholds the user entered (decision of 02-Dec-2026).
/// Each quantity (temperature, pressure) has at most one active alarm. A value
/// below the low limit gives type Low, above the high limit type High, and a
/// value on a limit is still in range. When the value goes straight from one
/// side to the other, the old event ends and a new one starts at the same
/// time. No hysteresis in version 1. The engine keeps the active events, so
/// one instance must live for the whole run. It is thread-safe.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class AlarmEngine
{
    private readonly object _lock = new();
    private readonly Dictionary<AlarmQuantity, AlarmEvent> _active = new();
    // There is only one AlarmEngine for the whole run. It is registered as a singleton in Program.cs, and
    // its class header says "one instance must live for the whole run."
    // So _active is one dictionary that lives as long as the app.

    /// <summary>A snapshot of the alarms that are active now, oldest first.</summary>
    public IReadOnlyList<AlarmEvent> ActiveAlarms
    {
        get
        {
            lock (_lock)
            {
                return _active.Values.OrderBy(a => a.StartUtc).Select(Copy).ToList();
            }
        }
    }

    /// <summary>
    /// Checks one pair of readings against the thresholds.
    /// </summary>
    /// <returns>The alarms that started or ended because of this reading; empty when nothing changed.</returns>
    /// <param name="timestampUtc">The time the readings were received, in UTC.</param>
    /// <param name="temperature">The temperature in degrees Celsius.</param>
    /// <param name="pressure">The pressure in mbar.</param>
    /// <param name="temperatureRange">The user's temperature limits.</param>
    /// <param name="pressureRange">The user's pressure limits.</param>
    /// <Exceptions>
    /// ArgumentException when a reading is not a real number. ArgumentNullException when a range is null.
    /// </Exceptions>
    /// <remarks>
    /// A reading that could not be understood never reaches the engine, so a
    /// non-finite value is a programming error and is refused.
    /// </remarks>
    public IReadOnlyList<AlarmChange> Evaluate(
        DateTime timestampUtc,
        double temperature,
        double pressure,
        ThresholdRange temperatureRange,
        ThresholdRange pressureRange)
    {
        ArgumentNullException.ThrowIfNull(temperatureRange);
        ArgumentNullException.ThrowIfNull(pressureRange);
        if (!double.IsFinite(temperature))
        {
            throw new ArgumentException("The temperature must be a real number.", nameof(temperature));
        }
        // Why the check for value from device?
        //AlarmEngine is pure logic in the Core project. It doesn't know where its numbers come from. 
        // Today the caller is AcquisitionService. Tomorrow it could be a test, a replay of saved data, or the held simulation values. 
        // It's good practice for such a class to protect itself instead of trusting every caller.

        if (!double.IsFinite(pressure))
        {
            throw new ArgumentException("The pressure must be a real number.", nameof(pressure));
        }

        var changes = new List<AlarmChange>();
        lock (_lock)
        {
            Check(changes, timestampUtc, AlarmQuantity.Temperature, temperature, temperatureRange); // if alarm, it changes the List signal
            Check(changes, timestampUtc, AlarmQuantity.Pressure, pressure, pressureRange);
        }

        return changes;
    }

    /// <summary>
    /// Ends every active alarm, for example when the connection is closed or lost.
    /// </summary>
    /// <returns>One Ended change for each alarm that was active.</returns>
    /// <param name="timestampUtc">The time of the disconnect, in UTC.</param>
    /// <Exceptions>None.</Exceptions>
    /// <remarks>
    /// Without readings nothing can be said about the values, so open events
    /// are closed instead of staying open for ever in the database.
    /// </remarks>
    public IReadOnlyList<AlarmChange> CloseAll(DateTime timestampUtc)
    {
        var changes = new List<AlarmChange>();
        lock (_lock)
        {
            foreach (var alarm in _active.Values.OrderBy(a => a.StartUtc))
            {
                alarm.EndUtc = timestampUtc;
                changes.Add(new AlarmChange(AlarmChangeKind.Ended, alarm));
            }

            _active.Clear();
        }

        return changes;
    }

    /// <summary>
    /// Records that the user acknowledged an active alarm, so snapshots show it.
    /// </summary>
    /// <returns>True when an active alarm with that Id was found.</returns>
    /// <param name="id">The database Id of the alarm.</param>
    /// <Exceptions>None.</Exceptions>
    /// <remarks>
    /// An alarm that could not be saved has no Id and cannot be acknowledged.
    /// </remarks>
    public bool MarkAcknowledged(long id)
    {
        // function runs when user clicks Ok on alarm pop-up
        //he pop-up's OK button is (click)="acknowledge(alarm.id)" (app.html:26)
        lock (_lock)
        {
            var alarm = _active.Values.FirstOrDefault(a => a.Id == id && id != 0);
            if (alarm is null)
            {
                return false;
            }

            alarm.Acknowledged = true;
            return true;
        }
    }

    /// <summary>
    /// Compares one value with its limits and ends or starts the alarm of that quantity.
    /// </summary>
    /// <returns>Nothing. The changes are added to the list that was passed in.</returns>
    /// <param name="changes">The list that receives an Ended change and then a Started change, when they happen.</param>
    /// <param name="timestampUtc">The time of the reading, in UTC.</param>
    /// <param name="quantity">Which quantity the value belongs to.</param>
    /// <param name="value">The reading, in the unit of the quantity.</param>
    /// <param name="range">The limits for this quantity.</param>
    /// <Exceptions>None.</Exceptions>
    /// <remarks>
    /// The caller holds the lock. An alarm that stays the same type is left
    /// untouched; a change from Low to High ends the old event and starts a new one.
    /// </remarks>
    private void Check(List<AlarmChange> changes, DateTime timestampUtc, AlarmQuantity quantity, double value, ThresholdRange range)
    {
        AlarmType? type = null;
        if (range.IsBelowLow(value))
        {
            type = AlarmType.Low;
        }
        else if (range.IsAboveHigh(value))
        {
            type = AlarmType.High;
        }

        _active.TryGetValue(quantity, out var active);
        var changed = active is not null && active.Type != type;

        if (active is not null && (type is null || changed))
        {
            active.EndUtc = timestampUtc;
            _active.Remove(quantity);
            changes.Add(new AlarmChange(AlarmChangeKind.Ended, active));
        }

        if (type is not null && (active is null || changed))
        {
            var started = new AlarmEvent
            {
                StartUtc = timestampUtc,
                Quantity = quantity,
                Type = type.Value,
                Value = value,
                Limit = type == AlarmType.Low ? range.Low : range.High,
            };
            _active[quantity] = started;
            changes.Add(new AlarmChange(AlarmChangeKind.Started, started));
        }
    }

    /// <summary>
    /// Makes a copy of an alarm event, so a snapshot cannot be changed by the engine later.
    /// </summary>
    /// <returns>A new event with the same field values.</returns>
    /// <param name="a">The event to copy.</param>
    /// <Exceptions>None.</Exceptions>
    private static AlarmEvent Copy(AlarmEvent a) => new()
    {
        // For thread safety and outsidecode not changing engine state
        Id = a.Id,
        StartUtc = a.StartUtc,
        EndUtc = a.EndUtc,
        Quantity = a.Quantity,
        Type = a.Type,
        Value = a.Value,
        Limit = a.Limit,
        Acknowledged = a.Acknowledged,
    };
}
