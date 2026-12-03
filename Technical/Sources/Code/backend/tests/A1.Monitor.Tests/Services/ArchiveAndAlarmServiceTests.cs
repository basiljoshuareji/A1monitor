using A1.Monitor.Core.Alarms;
using A1.Monitor.Core.Archive;
using A1.Monitor.Core.Errors;
using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;
using A1.Monitor.Infrastructure.Device;
using A1.Monitor.Infrastructure.Services;
using A1.Monitor.Tests.Support;
using Serilog;

namespace A1.Monitor.Tests.Services;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the archive query (FR-DAT-03, FR-DAT-04, FR-DAT-06) and the alarm history and
/// acknowledgement (FR-ALM-03, FR-ALM-04).
/// </summary>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class ArchiveAndAlarmServiceTests
{
    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();
    private static readonly DateTime T0 = new(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc);

    private FakeSampleRepository _samples = null!;
    private SettingsService _settings = null!;
    private ArchiveService _archive = null!;

    /// <summary>Creates the archive service on a fake repository.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestInitialize]
    public void Setup()
    {
        _samples = new FakeSampleRepository();
        _settings = new SettingsService(new FakeSettingsStore(), Logger);
        _archive = new ArchiveService(_samples, _settings, new FixedClock(T0.AddDays(10)));
    }

    //////////////////////////////////////////////////////////////////////////
    /// <summary>
    /// A clock that always says the same moment, so the "end is not in the future" check does not depend on the real date.
    /// </summary>
    //////////////////////////////////////////////////////////////////////////
    private sealed class FixedClock : TimeProvider
    {
        private readonly DateTimeOffset _now;

        /// <summary>Creates the clock.</summary>
        /// <returns>Nothing.</returns>
        /// <param name="nowUtc">The moment that the clock reports.</param>
        /// <Exceptions>None.</Exceptions>
        public FixedClock(DateTime nowUtc) => _now = new DateTimeOffset(nowUtc, TimeSpan.Zero);

        /// <summary>Gives the fixed moment.</summary>
        /// <returns>The moment that was given to the constructor.</returns>
        /// <Exceptions>None.</Exceptions>
        public override DateTimeOffset GetUtcNow() => _now;
    }

    /// <summary>
    /// Makes a sample that was taken some seconds after T0, with the limits 15 to 50 degrees and 300 to 1100 mbar.
    /// </summary>
    /// <returns>The new sample.</returns>
    /// <param name="seconds">How many seconds after T0 the sample was taken.</param>
    /// <param name="temperature">The temperature in degrees Celsius.</param>
    /// <param name="temperatureOk">The stored flag that tells if the temperature was in range.</param>
    /// <Exceptions>None.</Exceptions>
    private static Sample Make(int seconds, double temperature = 25, bool temperatureOk = true) => new()
    {
        TimestampUtc = T0.AddSeconds(seconds),
        Temperature = temperature,
        Pressure = 650,
        TemperatureInRange = temperatureOk,
        PressureInRange = true,
        TempLow = 15,
        TempHigh = 50,
        PresLow = 300,
        PresHigh = 1100,
    };

    /// <summary>
    /// Saves the samples in the fake sample repository, one by one.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="samples">The samples to save.</param>
    /// <Exceptions>None.</Exceptions>
    private async Task StoreAsync(IEnumerable<Sample> samples)
    {
        foreach (var sample in samples)
        {
            await _samples.AddAsync(sample);
        }
    }

    /// <summary>A range is reduced to the point budget and reports how many samples it found.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Query_ReducesToTheBudget()
    {
        await StoreAsync(Enumerable.Range(0, 1000).Select(i => Make(i)));

        var result = await _archive.QueryAsync(T0, T0.AddSeconds(2000), 100, ArchiveThresholdMode.Stored);

        Assert.AreEqual(1000, result.SampleCount);
        Assert.IsLessThanOrEqualTo(100, result.Points.Count);
        Assert.AreEqual(ArchiveThresholdMode.Stored, result.Mode);
        Assert.AreEqual(T0, result.FromUtc);
    }

    /// <summary>Only samples inside the range are used.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Query_UsesOnlyTheRange()
    {
        await StoreAsync(Enumerable.Range(0, 100).Select(i => Make(i)));

        var result = await _archive.QueryAsync(T0.AddSeconds(10), T0.AddSeconds(19), 5000, ArchiveThresholdMode.Stored);

        Assert.AreEqual(10, result.SampleCount);
        Assert.HasCount(10, result.Points);
    }

    /// <summary>The user chooses: stored mode uses the stored flags, current mode uses the limits set now.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Query_StoredAndCurrentModes_ColourDifferently()
    {
        await StoreAsync(new[] { Make(0, 25, temperatureOk: false), Make(1, 55, temperatureOk: true) });

        var stored = await _archive.QueryAsync(T0, T0.AddSeconds(5), 100, ArchiveThresholdMode.Stored);
        var current = await _archive.QueryAsync(T0, T0.AddSeconds(5), 100, ArchiveThresholdMode.Current);

        CollectionAssert.AreEqual(new[] { false, true }, stored.Points.Select(p => p.TemperatureInRange).ToArray());
        CollectionAssert.AreEqual(new[] { true, false }, current.Points.Select(p => p.TemperatureInRange).ToArray());
    }

    /// <summary>Current mode follows the limits as they are when the query is made.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task CurrentMode_FollowsChangedLimits()
    {
        await StoreAsync(new[] { Make(0, 55) });
        _settings.UpdateThresholds(new ThresholdSettings { Low = 15, High = 60 }, new ThresholdSettings { Low = 300, High = 1100 });

        var result = await _archive.QueryAsync(T0, T0.AddSeconds(5), 100, ArchiveThresholdMode.Current);

        Assert.IsTrue(result.Points[0].TemperatureInRange);
        Assert.AreEqual(60.0, result.Points[0].TempHigh);
    }

    /// <summary>An empty range gives an empty answer.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Query_OfAnEmptyRange_IsEmpty()
    {
        var result = await _archive.QueryAsync(T0, T0.AddHours(1), 100, ArchiveThresholdMode.Stored);

        Assert.AreEqual(0, result.SampleCount);
        Assert.IsEmpty(result.Points);
    }

    /// <summary>A bad range or budget is refused with friendly messages.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Query_WithBadInput_IsRefused()
    {
        var backwards = await Assert.ThrowsExactlyAsync<RequestValidationException>(
            () => _archive.QueryAsync(T0.AddHours(1), T0, 100, ArchiveThresholdMode.Stored));
        var tooFew = await Assert.ThrowsExactlyAsync<RequestValidationException>(
            () => _archive.QueryAsync(T0, T0.AddHours(1), 5, ArchiveThresholdMode.Stored));
        var tooMany = await Assert.ThrowsExactlyAsync<RequestValidationException>(
            () => _archive.QueryAsync(T0, T0.AddHours(1), 50000, ArchiveThresholdMode.Stored));
        var both = await Assert.ThrowsExactlyAsync<RequestValidationException>(
            () => _archive.QueryAsync(T0, T0, 1, ArchiveThresholdMode.Stored));
        var tooEarly = await Assert.ThrowsExactlyAsync<RequestValidationException>(
            () => _archive.QueryAsync(ArchiveService.EarliestStartUtc.AddMinutes(-1), T0, 100, ArchiveThresholdMode.Stored));

        Assert.AreEqual("The end time must be after the start time.", backwards.Errors[0]);
        StringAssert.Contains(tooFew.Errors[0], "between 10 and 20000");
        StringAssert.Contains(tooMany.Errors[0], "between 10 and 20000");
        Assert.HasCount(2, both.Errors);
        Assert.AreEqual("The start date cannot be before 1 December 2026.", tooEarly.Errors[0]);
    }

    /// <summary>An end that is later than the current moment is refused; an end at the current moment is accepted.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Query_EndingInTheFuture_IsRefused()
    {
        var now = T0.AddDays(10);

        var future = await Assert.ThrowsExactlyAsync<RequestValidationException>(
            () => _archive.QueryAsync(T0, now.AddMinutes(5), 100, ArchiveThresholdMode.Stored));
        var accepted = await _archive.QueryAsync(T0, now, 100, ArchiveThresholdMode.Stored);

        Assert.AreEqual("The end date and time cannot be in the future.", future.Errors[0]);
        Assert.AreEqual(now, accepted.ToUtc);
    }

    /// <summary>A start exactly at 1 December 2026, local midnight, is accepted.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Query_StartingAtTheEarliestStart_IsAccepted()
    {
        var result = await _archive.QueryAsync(ArchiveService.EarliestStartUtc, T0, 100, ArchiveThresholdMode.Stored);

        Assert.AreEqual(ArchiveService.EarliestStartUtc, result.FromUtc);
    }

    /// <summary>A range with too many samples is refused instead of loaded.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Query_WithTooManyRows_IsRefused()
    {
        _samples.RangeOverride = new BigList(ArchiveService.MaxRows + 1);

        var error = await Assert.ThrowsExactlyAsync<RequestValidationException>(
            () => _archive.QueryAsync(T0, T0.AddDays(5), 100, ArchiveThresholdMode.Stored));

        StringAssert.Contains(error.Errors[0], "too many readings");
    }

    /// <summary>The alarm history needs a range that ends after it starts.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task AlarmHistory_NeedsAValidRange()
    {
        var service = new AlarmService(new FakeAlarmRepository(), new AlarmEngine(), new LiveState());

        await Assert.ThrowsExactlyAsync<RequestValidationException>(() => service.GetRangeAsync(T0, T0));
    }

    /// <summary>
    /// Acknowledging keeps the history, marks the alarm in the repository and in the live list of
    /// active alarms, and a new alarm shows again (FR-ALM-04).
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public async Task Acknowledge_KeepsTheHistoryAndUpdatesTheActiveList()
    {
        var repository = new FakeAlarmRepository();
        var engine = new AlarmEngine();
        var live = new LiveState();
        var service = new AlarmService(repository, engine, live);
        var started = engine.Evaluate(T0, 60, 650, new ThresholdRange(15, 50), new ThresholdRange(300, 1100)).Single().Alarm;
        await repository.SaveAsync(started);

        Assert.IsTrue(await service.AcknowledgeAsync(started.Id));
        Assert.IsFalse(await service.AcknowledgeAsync(999));

        Assert.IsTrue(service.GetActive().Single().Acknowledged);
        Assert.IsTrue(live.Snapshot().ActiveAlarms.Single().Acknowledged);
        Assert.IsTrue((await service.GetRangeAsync(T0.AddMinutes(-1), T0.AddMinutes(1))).Single().Acknowledged);

        engine.Evaluate(T0.AddSeconds(1), 30, 650, new ThresholdRange(15, 50), new ThresholdRange(300, 1100));
        var next = engine.Evaluate(T0.AddSeconds(2), 61, 650, new ThresholdRange(15, 50), new ThresholdRange(300, 1100)).Single().Alarm;
        Assert.IsFalse(next.Acknowledged);
    }

    //////////////////////////////////////////////////////////////////////////
    /// <summary>
    /// A read-only list of the given size that holds the same sample everywhere, so a test can
    /// pretend to have half a million rows without using the memory for them.
    /// </summary>
    //////////////////////////////////////////////////////////////////////////
    private sealed class BigList : IReadOnlyList<Sample>
    {
        private readonly Sample _sample = new();

        /// <summary>
        /// Creates the list with a fixed number of entries.
        /// </summary>
        /// <returns>Nothing.</returns>
        /// <param name="count">How many entries the list reports.</param>
        /// <Exceptions>None.</Exceptions>
        public BigList(int count)
        {
            Count = count;
        }

        public int Count { get; }

        public Sample this[int index] => _sample;

        /// <summary>
        /// Walks through the list and gives the same sample for every entry.
        /// </summary>
        /// <returns>An enumerator that gives the sample as many times as the count.</returns>
        /// <Exceptions>None.</Exceptions>
        public IEnumerator<Sample> GetEnumerator()
        {
            for (var i = 0; i < Count; i++)
            {
                yield return _sample;
            }
        }

        /// <summary>
        /// The non-generic version of GetEnumerator, which calls the generic one.
        /// </summary>
        /// <returns>The same enumerator as the generic version.</returns>
        /// <Exceptions>None.</Exceptions>
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
