using A1.Monitor.Core.Alarms;
using A1.Monitor.Core.Models;

namespace A1.Monitor.Tests.Core;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the alarm rule: below the low limit or above the high limit starts an alarm,
/// and the record says which one (FR-ALM-01, FR-ALM-03).
/// </summary>
/// <remarks>
/// The user's limits are 15 to 50 C for temperature and 300 to 1100 mbar for pressure.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class AlarmEngineTests
{
    private static readonly ThresholdRange Temperature = new(15.0, 50.0);
    private static readonly ThresholdRange Pressure = new(300.0, 1100.0);
    private static readonly DateTime T0 = new(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc);

    private readonly AlarmEngine _engine = new();

    /// <summary>
    /// Gives one pair of readings to the alarm engine, with the standard limits and a time that starts at T0.
    /// </summary>
    /// <returns>The alarm changes that this reading caused.</returns>
    /// <param name="temperature">The temperature in degrees Celsius.</param>
    /// <param name="pressure">The pressure in mbar.</param>
    /// <param name="seconds">How many seconds after T0 the reading was received.</param>
    /// <Exceptions>ArgumentException when a reading is not a real number.</Exceptions>
    private IReadOnlyList<AlarmChange> Evaluate(double temperature, double pressure, int seconds = 0)
    {
        return _engine.Evaluate(T0.AddSeconds(seconds), temperature, pressure, Temperature, Pressure);
    }

    /// <summary>Values inside the limits, and exactly on a limit, raise nothing.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="temperature">A test input; see the DataRow attributes.</param>
    /// <param name="pressure">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(25.0, 650.0)]
    [DataRow(15.0, 300.0)]
    [DataRow(50.0, 1100.0)]
    public void InRange_RaisesNothing(double temperature, double pressure)
    {
        Assert.IsEmpty(Evaluate(temperature, pressure));
        Assert.IsEmpty(_engine.ActiveAlarms);
    }

    /// <summary>A temperature below the low limit starts a Low alarm with the value and the broken limit.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void TemperatureBelowLow_StartsALowAlarm()
    {
        var changes = Evaluate(12.4, 650);

        Assert.HasCount(1, changes);
        Assert.AreEqual(AlarmChangeKind.Started, changes[0].Kind);
        var alarm = changes[0].Alarm;
        Assert.AreEqual(AlarmQuantity.Temperature, alarm.Quantity);
        Assert.AreEqual(AlarmType.Low, alarm.Type);
        Assert.AreEqual(12.4, alarm.Value);
        Assert.AreEqual(15.0, alarm.Limit);
        Assert.AreEqual(T0, alarm.StartUtc);
        Assert.IsNull(alarm.EndUtc);
        Assert.IsFalse(alarm.Acknowledged);
    }

    /// <summary>A pressure above the high limit starts a High alarm.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void PressureAboveHigh_StartsAHighAlarm()
    {
        var changes = Evaluate(25, 1150);

        Assert.HasCount(1, changes);
        Assert.AreEqual(AlarmQuantity.Pressure, changes[0].Alarm.Quantity);
        Assert.AreEqual(AlarmType.High, changes[0].Alarm.Type);
        Assert.AreEqual(1150.0, changes[0].Alarm.Value);
        Assert.AreEqual(1100.0, changes[0].Alarm.Limit);
    }

    /// <summary>While the value stays out of range there is one alarm, not one per sample.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void StayingOutOfRange_DoesNotRaiseAgain()
    {
        Evaluate(55, 650, 0);

        Assert.IsEmpty(Evaluate(56, 650, 1));
        Assert.IsEmpty(Evaluate(60, 650, 2));
        Assert.HasCount(1, _engine.ActiveAlarms);
    }

    /// <summary>When the value comes back in range the same alarm ends, with its end time.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void BackInRange_EndsTheSameAlarm()
    {
        var started = Evaluate(55, 650, 0)[0].Alarm;

        var changes = Evaluate(40, 650, 5);

        Assert.HasCount(1, changes);
        Assert.AreEqual(AlarmChangeKind.Ended, changes[0].Kind);
        Assert.AreSame(started, changes[0].Alarm);
        Assert.AreEqual(T0.AddSeconds(5), started.EndUtc);
        Assert.IsEmpty(_engine.ActiveAlarms);
    }

    /// <summary>A value that jumps from below the low limit to above the high limit ends one alarm and starts the next.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void LowToHigh_EndsOneAndStartsTheOther()
    {
        Evaluate(10, 650, 0);

        var changes = Evaluate(60, 650, 1);

        Assert.HasCount(2, changes);
        Assert.AreEqual(AlarmChangeKind.Ended, changes[0].Kind);
        Assert.AreEqual(AlarmType.Low, changes[0].Alarm.Type);
        Assert.AreEqual(AlarmChangeKind.Started, changes[1].Kind);
        Assert.AreEqual(AlarmType.High, changes[1].Alarm.Type);
        Assert.AreEqual(50.0, changes[1].Alarm.Limit);
        Assert.HasCount(1, _engine.ActiveAlarms);
    }

    /// <summary>Temperature and pressure alarms are independent.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void TemperatureAndPressure_AreIndependent()
    {
        var started = Evaluate(60, 200, 0);
        Assert.HasCount(2, started);

        var changes = Evaluate(30, 200, 1);

        Assert.HasCount(1, changes);
        Assert.AreEqual(AlarmQuantity.Temperature, changes[0].Alarm.Quantity);
        Assert.AreEqual(AlarmChangeKind.Ended, changes[0].Kind);
        Assert.AreEqual(AlarmQuantity.Pressure, _engine.ActiveAlarms.Single().Quantity);
    }

    /// <summary>Changing the limits while an alarm is active ends it at the next sample (FR-THR-04).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void RaisingTheHighLimit_EndsTheAlarmOnTheNextSample()
    {
        Evaluate(55, 650, 0);

        var changes = _engine.Evaluate(T0.AddSeconds(1), 55, 650, new ThresholdRange(15, 60), Pressure);

        Assert.HasCount(1, changes);
        Assert.AreEqual(AlarmChangeKind.Ended, changes[0].Kind);
    }

    /// <summary>Closing everything ends all active alarms and clears the engine.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void CloseAll_EndsEveryActiveAlarm()
    {
        Evaluate(60, 200, 0);

        var changes = _engine.CloseAll(T0.AddSeconds(9));

        Assert.HasCount(2, changes);
        Assert.IsTrue(changes.All(c => c.Kind == AlarmChangeKind.Ended && c.Alarm.EndUtc == T0.AddSeconds(9)));
        Assert.IsEmpty(_engine.ActiveAlarms);
        Assert.IsEmpty(_engine.CloseAll(T0.AddSeconds(10)));
    }

    /// <summary>The active-alarm list is a snapshot, so a caller cannot change the engine's state.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void ActiveAlarms_IsASnapshot()
    {
        Evaluate(60, 650, 0);

        var snapshot = _engine.ActiveAlarms;
        snapshot[0].Acknowledged = true;
        snapshot[0].Value = -1;

        Assert.IsFalse(_engine.ActiveAlarms[0].Acknowledged);
        Assert.AreEqual(60.0, _engine.ActiveAlarms[0].Value);
    }

    /// <summary>Only an active alarm with a database Id can be acknowledged.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void MarkAcknowledged_NeedsAnActiveAlarmWithAnId()
    {
        var alarm = Evaluate(60, 650, 0)[0].Alarm;

        Assert.IsFalse(_engine.MarkAcknowledged(0), "An alarm without an Id cannot be acknowledged.");
        Assert.IsFalse(_engine.MarkAcknowledged(99));

        alarm.Id = 7;
        Assert.IsTrue(_engine.MarkAcknowledged(7));
        Assert.IsTrue(_engine.ActiveAlarms[0].Acknowledged);
    }

    /// <summary>A new alarm after an acknowledged one shows again, unacknowledged.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void NewAlarm_StartsUnacknowledged()
    {
        var first = Evaluate(60, 650, 0)[0].Alarm;
        first.Id = 1;
        _engine.MarkAcknowledged(1);
        Evaluate(30, 650, 1);

        var second = Evaluate(61, 650, 2)[0].Alarm;

        Assert.IsFalse(second.Acknowledged);
    }

    /// <summary>A reading that is not a real number is a programming error and is refused.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void NotANumber_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(() => Evaluate(double.NaN, 650));
        Assert.ThrowsExactly<ArgumentException>(() => Evaluate(25, double.PositiveInfinity));
        Assert.ThrowsExactly<ArgumentNullException>(() => _engine.Evaluate(T0, 25, 650, null!, Pressure));
    }
}
