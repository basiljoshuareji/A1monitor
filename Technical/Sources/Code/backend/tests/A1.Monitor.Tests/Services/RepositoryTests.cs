using A1.Monitor.Core.Models;
using A1.Monitor.Infrastructure.Data;
using A1.Monitor.Tests.Support;

namespace A1.Monitor.Tests.Services;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the sample and alarm repositories on an in-memory database.
/// </summary>
/// <remarks>
/// These prove the query logic and the mapping. The SQL Server tables themselves are proved by the
/// migration run.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class RepositoryTests
{
    private static readonly DateTime T0 = new(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc);

    private TestDb _db = null!;
    private SampleRepository _samples = null!;
    private AlarmRepository _alarms = null!;

    /// <summary>Creates repositories on a new empty database.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestInitialize]
    public void Setup()
    {
        _db = new TestDb();
        _samples = new SampleRepository(_db);
        _alarms = new AlarmRepository(_db);
    }

    /// <summary>
    /// Makes a sample in Simulation mode that was taken some seconds after T0, with the limits 15 to 50 degrees and 300 to 1100 mbar.
    /// </summary>
    /// <returns>The new sample.</returns>
    /// <param name="seconds">How many seconds after T0 the sample was taken.</param>
    /// <param name="temperature">The temperature in degrees Celsius.</param>
    /// <Exceptions>None.</Exceptions>
    private static Sample Make(int seconds, double temperature = 25) => new()
    {
        TimestampUtc = T0.AddSeconds(seconds),
        Temperature = temperature,
        Pressure = 650,
        Mode = DeviceMode.Simulation,
        TemperatureInRange = true,
        PressureInRange = true,
        TempLow = 15,
        TempHigh = 50,
        PresLow = 300,
        PresHigh = 1100,
    };

    /// <summary>A saved sample gets an Id and every field comes back, including the mode and the UTC kind.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Sample_RoundTrips()
    {
        var sample = Make(0, 24.8);
        await _samples.AddAsync(sample);

        var read = (await _samples.GetRangeAsync(T0.AddSeconds(-1), T0.AddSeconds(1), 10)).Single();

        Assert.IsGreaterThan(0, sample.Id);
        Assert.AreEqual(24.8, read.Temperature);
        Assert.AreEqual(DeviceMode.Simulation, read.Mode);
        Assert.AreEqual(DateTimeKind.Utc, read.TimestampUtc.Kind);
        Assert.AreEqual(T0, read.TimestampUtc);
        Assert.AreEqual(1100.0, read.PresHigh);
        Assert.IsTrue(read.PressureInRange);
    }

    /// <summary>A range returns samples oldest first, with both ends included, and respects the limit.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task SampleRange_IsOrderedInclusiveAndLimited()
    {
        foreach (var seconds in new[] { 30, 10, 20, 0, 40 })
        {
            await _samples.AddAsync(Make(seconds));
        }

        var range = await _samples.GetRangeAsync(T0.AddSeconds(10), T0.AddSeconds(30), 100);
        var limited = await _samples.GetRangeAsync(T0, T0.AddSeconds(100), 2);

        CollectionAssert.AreEqual(
            new[] { T0.AddSeconds(10), T0.AddSeconds(20), T0.AddSeconds(30) },
            range.Select(s => s.TimestampUtc).ToArray());
        CollectionAssert.AreEqual(new[] { T0, T0.AddSeconds(10) }, limited.Select(s => s.TimestampUtc).ToArray());
    }

    /// <summary>An empty range gives an empty list, and a bad limit is refused.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task EmptyRange_AndBadLimit()
    {
        Assert.IsEmpty(await _samples.GetRangeAsync(T0, T0.AddHours(1), 10));
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => _samples.GetRangeAsync(T0, T0.AddHours(1), 0));
    }

    /// <summary>A new alarm gets an Id, and ending it later changes only the end time.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Alarm_IsAddedThenEnded()
    {
        var alarm = new AlarmEvent
        {
            StartUtc = T0,
            Quantity = AlarmQuantity.Temperature,
            Type = AlarmType.High,
            Value = 55,
            Limit = 50,
        };
        await _alarms.SaveAsync(alarm);
        Assert.IsGreaterThan(0, alarm.Id);

        alarm.EndUtc = T0.AddSeconds(30);
        await _alarms.SaveAsync(alarm);

        var read = (await _alarms.GetRangeAsync(T0.AddMinutes(-1), T0.AddMinutes(1))).Single();
        Assert.AreEqual(T0.AddSeconds(30), read.EndUtc);
        Assert.AreEqual(AlarmQuantity.Temperature, read.Quantity);
        Assert.AreEqual(AlarmType.High, read.Type);
        Assert.AreEqual(55.0, read.Value);
        Assert.AreEqual(50.0, read.Limit);
        Assert.AreEqual(DateTimeKind.Utc, read.StartUtc.Kind);
        Assert.AreEqual(DateTimeKind.Utc, read.EndUtc!.Value.Kind);
    }

    /// <summary>
    /// An acknowledgement made while the alarm is active is not lost when the alarm engine later
    /// ends the alarm, because only the end time is written.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task EndingAnAlarm_KeepsTheAcknowledgement()
    {
        var alarm = new AlarmEvent { StartUtc = T0, Quantity = AlarmQuantity.Pressure, Type = AlarmType.Low, Value = 250, Limit = 300 };
        await _alarms.SaveAsync(alarm);
        Assert.IsTrue(await _alarms.AcknowledgeAsync(alarm.Id));

        alarm.EndUtc = T0.AddSeconds(10);
        await _alarms.SaveAsync(alarm);

        var read = (await _alarms.GetRangeAsync(T0.AddMinutes(-1), T0.AddMinutes(1))).Single();
        Assert.IsTrue(read.Acknowledged);
        Assert.AreEqual(T0.AddSeconds(10), read.EndUtc);
    }

    /// <summary>
    /// Alarms that are still open when the backend starts are ended at the time of the last stored sample (never before their start);
    /// alarms that already ended are left alone.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task CloseOpen_EndsTheStaleAlarms()
    {
        await _samples.AddAsync(Make(600));
        var stale = new AlarmEvent { StartUtc = T0.AddSeconds(100), Quantity = AlarmQuantity.Pressure, Type = AlarmType.High, Value = 900, Limit = 850 };
        var late = new AlarmEvent { StartUtc = T0.AddSeconds(700), Quantity = AlarmQuantity.Temperature, Type = AlarmType.High, Value = 60, Limit = 50 };
        var ended = new AlarmEvent { StartUtc = T0, EndUtc = T0.AddSeconds(5), Quantity = AlarmQuantity.Temperature, Type = AlarmType.Low, Value = 1, Limit = 15 };
        await _alarms.SaveAsync(stale);
        await _alarms.SaveAsync(late);
        await _alarms.SaveAsync(ended);

        var count = await _alarms.CloseOpenAsync();
        var rows = await _alarms.GetRangeAsync(T0, T0.AddHours(1));

        Assert.AreEqual(2, count);
        Assert.AreEqual(T0.AddSeconds(600), rows.Single(r => r.Id == stale.Id).EndUtc);
        Assert.AreEqual(T0.AddSeconds(700), rows.Single(r => r.Id == late.Id).EndUtc);
        Assert.AreEqual(T0.AddSeconds(5), rows.Single(r => r.Id == ended.Id).EndUtc);
        Assert.AreEqual(0, await _alarms.CloseOpenAsync());
    }

    /// <summary>Acknowledging an unknown alarm says so.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task AcknowledgingAnUnknownAlarm_ReturnsFalse()
    {
        Assert.IsFalse(await _alarms.AcknowledgeAsync(12345));
    }

    /// <summary>The alarm history is newest first and filtered by start time.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task AlarmHistory_IsNewestFirst()
    {
        foreach (var minutes in new[] { 5, 1, 3 })
        {
            await _alarms.SaveAsync(new AlarmEvent { StartUtc = T0.AddMinutes(minutes), Quantity = AlarmQuantity.Temperature, Type = AlarmType.High, Value = 60, Limit = 50 });
        }

        var all = await _alarms.GetRangeAsync(T0, T0.AddMinutes(10));
        var some = await _alarms.GetRangeAsync(T0.AddMinutes(2), T0.AddMinutes(4));

        CollectionAssert.AreEqual(new[] { T0.AddMinutes(5), T0.AddMinutes(3), T0.AddMinutes(1) }, all.Select(a => a.StartUtc).ToArray());
        Assert.HasCount(1, some);
    }

    /// <summary>Null arguments are refused.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task NullArguments_AreRefused()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => _samples.AddAsync(null!));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => _alarms.SaveAsync(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SampleRepository(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new AlarmRepository(null!));
    }
}
