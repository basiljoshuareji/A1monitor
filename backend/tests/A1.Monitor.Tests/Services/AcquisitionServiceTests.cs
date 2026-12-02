using A1.Monitor.Core.Alarms;
using A1.Monitor.Core.Device;
using A1.Monitor.Core.Live;
using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;
using A1.Monitor.Infrastructure.Device;
using A1.Monitor.Infrastructure.Protocol;
using A1.Monitor.Infrastructure.Services;
using A1.Monitor.Tests.Support;
using Serilog;

namespace A1.Monitor.Tests.Services;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the polling cycle: samples, alarms from the user's thresholds, database outages
/// and bad readings (FR-ACQ-01, FR-ACQ-05, FR-ALM-01, FR-DAT-01, FR-DAT-05).
/// </summary>
/// <remarks>
/// The mock device runs on a manual clock, so at 0 s it reads 25 C and 650 mbar. Simulation mode is
/// used to put exact values on the wire.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class AcquisitionServiceTests
{
    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();

    private ManualTimeProvider _clock = null!;
    private FakeSettingsStore _store = null!;
    private SettingsService _settings = null!;
    private RecordingNotifier _notifier = null!;
    private FakeSampleRepository _samples = null!;
    private FakeAlarmRepository _alarms = null!;
    private AlarmEngine _engine = null!;
    private LiveState _live = null!;
    private MockDevice _device = null!;
    private DeviceSessionService _session = null!;
    private AcquisitionService _service = null!;

    /// <summary>Builds the whole chain on fakes, with short database timings.</summary>
    /// <returns>Nothing.</returns>
    [TestInitialize]
    public void Setup()
    {
        _clock = new ManualTimeProvider();
        _store = new FakeSettingsStore();
        _settings = new SettingsService(_store, Logger);
        _notifier = new RecordingNotifier();
        _samples = new FakeSampleRepository();
        _alarms = new FakeAlarmRepository();
        _engine = new AlarmEngine();
        _live = new LiveState();
        _device = new MockDevice(Logger, _clock);
        _session = new DeviceSessionService(_device, new CliProtocol(), _settings, _notifier, Logger, TimeSpan.FromMilliseconds(200));
        _service = Create(_session);
    }

    private AcquisitionService Create(DeviceSessionService session)
    {
        var options = new AcquisitionOptions
        {
            DatabaseTimeout = TimeSpan.FromMilliseconds(100),
            DatabaseRetryInterval = TimeSpan.FromSeconds(10),
            FailuresBeforeNotice = 2,
        };
        return new AcquisitionService(session, _settings, _engine, _samples, _alarms, _notifier, _live, Logger, _clock, options);
    }

    private async Task ConnectInSimulationAsync()
    {
        await _session.ConnectAsync(null);
        await _session.SetModeAsync(DeviceMode.Simulation);
    }

    private async Task PollWithAsync(double temperature, double pressure)
    {
        await _session.SendSimulationInputAsync(temperature, pressure);
        Assert.IsTrue(await _service.PollOnceAsync());
    }

    /// <summary>Nothing is read or saved while the device is not connected.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public async Task WhenNotConnected_NothingHappens()
    {
        var produced = await _service.PollOnceAsync();

        Assert.IsFalse(produced);
        Assert.IsEmpty(_samples.Stored);
        Assert.IsEmpty(_notifier.Samples);
    }

    /// <summary>One cycle builds a sample, saves it, pushes it and updates the live state.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public async Task OneCycle_ProducesASample()
    {
        await _session.ConnectAsync(null);

        Assert.IsTrue(await _service.PollOnceAsync());

        var sample = _samples.Stored.Single();
        Assert.AreEqual(25.0, sample.Temperature, 1e-9);
        Assert.AreEqual(650.0, sample.Pressure, 1e-9);
        Assert.AreEqual(11.0, sample.CurrentMa, 1e-9);
        Assert.AreEqual(DeviceMode.Runtime, sample.Mode);
        Assert.IsTrue(sample.TemperatureInRange && sample.PressureInRange);
        Assert.AreEqual(15.0, sample.TempLow);
        Assert.AreEqual(1100.0, sample.PresHigh);
        Assert.AreEqual(_clock.GetUtcNow().UtcDateTime, sample.TimestampUtc);
        Assert.AreSame(sample, _notifier.Samples.Single());
        Assert.AreSame(sample, _live.Snapshot().LatestSample);
        Assert.IsTrue(_live.Snapshot().DatabaseAvailable);
    }

    /// <summary>A value above the user's high limit starts an alarm, which is saved, pushed and listed as active.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public async Task AValueAboveTheHighLimit_StartsAnAlarm()
    {
        await ConnectInSimulationAsync();

        await PollWithAsync(55, 650);

        var sample = _samples.Stored.Single();
        Assert.IsFalse(sample.TemperatureInRange);
        var row = _alarms.Rows.Single();
        Assert.AreEqual(AlarmQuantity.Temperature, row.Quantity);
        Assert.AreEqual(AlarmType.High, row.Type);
        Assert.AreEqual(55.0, row.Value);
        Assert.AreEqual(50.0, row.Limit);
        Assert.IsNull(row.EndUtc);
        Assert.AreEqual(AlarmChangeKind.Started, _notifier.Alarms.Single().Kind);
        Assert.HasCount(1, _live.Snapshot().ActiveAlarms);
    }

    /// <summary>A value below the user's low limit starts a Low alarm, and the record says so.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public async Task AValueBelowTheLowLimit_StartsALowAlarm()
    {
        await ConnectInSimulationAsync();

        await PollWithAsync(10, 650);

        var row = _alarms.Rows.Single();
        Assert.AreEqual(AlarmType.Low, row.Type);
        Assert.AreEqual(15.0, row.Limit);
    }

    /// <summary>When the value comes back in range the alarm ends, with its end time, in the database and on screen.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public async Task WhenTheValueComesBack_TheAlarmEnds()
    {
        await ConnectInSimulationAsync();
        await PollWithAsync(55, 650);
        _clock.Advance(TimeSpan.FromSeconds(3));

        await PollWithAsync(30, 650);

        var row = _alarms.Rows.Single();
        Assert.AreEqual(_clock.GetUtcNow().UtcDateTime, row.EndUtc);
        CollectionAssert.AreEqual(
            new[] { AlarmChangeKind.Started, AlarmChangeKind.Ended },
            _notifier.Alarms.Select(a => a.Kind).ToArray());
        Assert.IsEmpty(_live.Snapshot().ActiveAlarms);
    }

    /// <summary>The thresholds are the user's: raising the limit makes the same value fine again, with no device command.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public async Task ChangingTheThresholds_ChangesTheAlarmDecision()
    {
        await ConnectInSimulationAsync();
        await PollWithAsync(55, 650);
        var samplesBefore = _notifier.Samples.Count;

        _settings.UpdateThresholds(new ThresholdSettings { Low = 15, High = 60 }, new ThresholdSettings { Low = 300, High = 1100 });
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.IsTrue(await _service.PollOnceAsync());

        Assert.IsTrue(_samples.Stored.Last().TemperatureInRange);
        Assert.AreEqual(60.0, _samples.Stored.Last().TempHigh);
        Assert.AreEqual(AlarmChangeKind.Ended, _notifier.Alarms.Last().Kind);
        Assert.HasCount(samplesBefore + 1, _notifier.Samples);
    }

    /// <summary>The pressure alarm is separate from the temperature alarm.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public async Task APressureAlarm_IsSeparate()
    {
        await ConnectInSimulationAsync();
        _settings.UpdateThresholds(new ThresholdSettings { Low = 15, High = 50 }, new ThresholdSettings { Low = 300, High = 1000 });

        await PollWithAsync(25, 1050);

        var row = _alarms.Rows.Single();
        Assert.AreEqual(AlarmQuantity.Pressure, row.Quantity);
        Assert.AreEqual(AlarmType.High, row.Type);
        Assert.IsTrue(_samples.Stored.Single().TemperatureInRange);
        Assert.IsFalse(_samples.Stored.Single().PressureInRange);
    }

    /// <summary>When the database is down the live view and the alarms continue, and the user is warned once (FR-DAT-05).</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public async Task WhenTheDatabaseIsDown_LiveMonitoringContinues()
    {
        await ConnectInSimulationAsync();
        _samples.Fail = true;
        _alarms.Fail = true;

        await PollWithAsync(55, 650);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await PollWithAsync(56, 650);

        Assert.HasCount(2, _notifier.Samples);
        Assert.AreEqual(AlarmChangeKind.Started, _notifier.Alarms.Single().Kind);
        Assert.HasCount(1, _live.Snapshot().ActiveAlarms);
        Assert.IsFalse(_live.Snapshot().DatabaseAvailable);
        var warnings = _notifier.Notices.Where(n => n.Level == NoticeLevel.Warning).ToList();
        Assert.HasCount(1, warnings);
        StringAssert.Contains(warnings[0].Message, "database is not available");
    }

    /// <summary>While the database is down it is not retried at every cycle, only after the retry interval.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public async Task WhileTheDatabaseIsDown_SavingIsRetriedOnlyOccasionally()
    {
        await _session.ConnectAsync(null);
        _samples.Fail = true;
        await _service.PollOnceAsync();
        Assert.AreEqual(1, _samples.AddCalls);

        _clock.Advance(TimeSpan.FromSeconds(1));
        await _service.PollOnceAsync();
        Assert.AreEqual(1, _samples.AddCalls, "No retry inside the retry interval.");

        _clock.Advance(TimeSpan.FromSeconds(10));
        await _service.PollOnceAsync();
        Assert.AreEqual(2, _samples.AddCalls);
    }

    /// <summary>When the database comes back, saving resumes and the user is told.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public async Task WhenTheDatabaseComesBack_SavingResumes()
    {
        await _session.ConnectAsync(null);
        _samples.Fail = true;
        await _service.PollOnceAsync();
        _samples.Fail = false;
        _clock.Advance(TimeSpan.FromSeconds(11));

        await _service.PollOnceAsync();

        Assert.HasCount(1, _samples.Stored);
        Assert.IsTrue(_live.Snapshot().DatabaseAvailable);
        Assert.AreEqual(NoticeLevel.Info, _notifier.Notices.Last().Level);
    }

    /// <summary>A database that does not answer is given up after the short timeout, so the loop is not held up.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public async Task ADatabaseThatHangs_IsGivenUp()
    {
        await _session.ConnectAsync(null);
        _samples.Hang = true;

        var started = DateTime.UtcNow;
        Assert.IsTrue(await _service.PollOnceAsync());

        Assert.IsLessThan(TimeSpan.FromSeconds(2), DateTime.UtcNow - started);
        Assert.HasCount(1, _notifier.Samples);
        Assert.IsFalse(_live.Snapshot().DatabaseAvailable);
    }

    /// <summary>A bad reading is skipped and counted; after several in a row the user is told once; a good reading resets it (FR-ACQ-05).</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public async Task BadReadings_AreSkippedAndReportedOnce()
    {
        var device = new ScriptedDevice
        {
            Responder = command => command == "get mode" ? new[] { "RSP RUNTIME" } : Array.Empty<string>(),
        };
        var session = new DeviceSessionService(device, new CliProtocol(), _settings, _notifier, Logger, TimeSpan.FromMilliseconds(60));
        var service = Create(session);
        await session.ConnectAsync(null);

        await service.RunCycleAsync(CancellationToken.None);
        Assert.IsEmpty(_notifier.Notices, "One bad reading is not worth a message.");
        await service.RunCycleAsync(CancellationToken.None);
        await service.RunCycleAsync(CancellationToken.None);

        Assert.HasCount(1, _notifier.Notices);
        StringAssert.Contains(_notifier.Notices[0].Message, "not answering");
        Assert.IsEmpty(_samples.Stored);
        Assert.AreEqual(ConnectionState.Connected, session.Status.State, "A bad reading does not close the connection.");

        device.Responder = command => command switch
        {
            "get temperature C" => new[] { "RSP 25.00 C" },
            "get pressure mbar" => new[] { "RSP 650.00 hPa" },
            _ => new[] { "ACK 0" },
        };
        await service.RunCycleAsync(CancellationToken.None);
        Assert.HasCount(1, _samples.Stored);
    }

    /// <summary>A cycle never throws, even when the device vanished between the check and the read.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public async Task ACycle_NeverThrows()
    {
        await _session.ConnectAsync(null);
        _device.SimulateConnectionLoss("test");

        await _service.RunCycleAsync(CancellationToken.None);
    }

    /// <summary>When the connection closes, open alarms are closed and the live state is cleared.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public async Task OnDisconnect_OpenAlarmsAreClosed()
    {
        await ConnectInSimulationAsync();
        _settings.UpdateThresholds(new ThresholdSettings { Low = 15, High = 50 }, new ThresholdSettings { Low = 300, High = 1000 });
        await PollWithAsync(55, 1050);
        Assert.HasCount(2, _live.Snapshot().ActiveAlarms);
        _clock.Advance(TimeSpan.FromSeconds(5));

        await _session.DisconnectAsync();

        Assert.IsTrue(_alarms.Rows.All(r => r.EndUtc == _clock.GetUtcNow().UtcDateTime));
        Assert.HasCount(2, _notifier.Alarms.Where(a => a.Kind == AlarmChangeKind.Ended).ToList());
        Assert.IsEmpty(_live.Snapshot().ActiveAlarms);
        Assert.IsNull(_live.Snapshot().LatestSample);
    }

    /// <summary>The loop polls on its own, and stopping the service releases the port.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public async Task TheLoop_PollsAndReleasesThePortOnStop()
    {
        var realClockService = new AcquisitionService(_session, _settings, _engine, _samples, _alarms, _notifier, _live, Logger);
        await _session.ConnectAsync(null);

        await realClockService.StartAsync(CancellationToken.None);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (_samples.Stored.Count < 2 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        await realClockService.StopAsync(CancellationToken.None);

        Assert.IsGreaterThanOrEqualTo(2, _samples.Stored.Count);
        Assert.IsFalse(_device.IsConnected);
        Assert.AreEqual(ConnectionState.Disconnected, _session.Status.State);
    }
}
