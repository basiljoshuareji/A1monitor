using A1.Monitor.Core.Errors;
using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;
using A1.Monitor.Infrastructure.Services;
using A1.Monitor.Tests.Support;
using Serilog;

namespace A1.Monitor.Tests.Services;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests that settings are checked a second time in the backend, saved, and announced (NFR-REL-03).
/// </summary>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class SettingsServiceTests
{
    private FakeSettingsStore _store = null!;
    private SettingsService _service = null!;
    private List<AppSettings> _changes = null!;

    /// <summary>Creates a service on an empty in-memory store.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestInitialize]
    public void Setup()
    {
        _store = new FakeSettingsStore();
        _service = new SettingsService(_store, new LoggerConfiguration().CreateLogger());
        _changes = new List<AppSettings>();
        _service.Changed += _changes.Add;
    }

    /// <summary>A first run starts with the defaults and no warning.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void FirstRun_UsesTheDefaults()
    {
        Assert.IsNull(_service.LoadWarning);
        Assert.AreEqual(1, _service.Current.AcquisitionRateSeconds);
        Assert.AreEqual(29.0, _service.Current.Temperature.High);
    }

    /// <summary>A corrupt file gives a warning that the UI can show (FR-CFG-06).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void CorruptFile_WarningIsKept()
    {
        var store = new FakeSettingsStore { Warning = "The settings file could not be read." };

        var service = new SettingsService(store, new LoggerConfiguration().CreateLogger());

        Assert.AreEqual("The settings file could not be read.", service.LoadWarning);
        Assert.AreEqual(1, service.Current.AcquisitionRateSeconds);
    }

    /// <summary>Valid thresholds are saved, applied and announced.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void UpdateThresholds_SavesAndAnnounces()
    {
        var result = _service.UpdateThresholds(
            new ThresholdSettings { Low = 20, High = 30 },
            new ThresholdSettings { Low = 400, High = 900 });

        Assert.AreEqual(20.0, result.Temperature.Low);
        Assert.AreEqual(900.0, _service.Current.Pressure.High);
        Assert.AreEqual(30.0, _store.Saved!.Temperature.High);
        Assert.HasCount(1, _changes);
        Assert.AreEqual(400.0, _changes[0].Pressure.Low);
    }

    /// <summary>A threshold change is written to the log with its new values (FR-LOG-03); a refused one is not.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void UpdateThresholds_IsLogged()
    {
        var (logger, sink) = CapturingSink.Create();
        var service = new SettingsService(new FakeSettingsStore(), logger);

        service.UpdateThresholds(new ThresholdSettings { Low = 22, High = 28 }, new ThresholdSettings { Low = 500, High = 800 });
        Assert.ThrowsExactly<RequestValidationException>(() => service.UpdateThresholds(
            new ThresholdSettings { Low = 40, High = 20 },
            new ThresholdSettings { Low = 400, High = 900 }));

        Assert.HasCount(1, sink.Find(Serilog.Events.LogEventLevel.Information, "Thresholds changed: temperature 22 to 28 C, pressure 500 to 800 mbar."));
        Assert.HasCount(1, sink.Events.Where(e => e.RenderMessage().StartsWith("Thresholds changed", StringComparison.Ordinal)).ToList());
    }

    /// <summary>A rate change is written to the log.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void UpdateRate_IsLogged()
    {
        var (logger, sink) = CapturingSink.Create();
        var service = new SettingsService(new FakeSettingsStore(), logger);

        service.UpdateRate(3);

        Assert.HasCount(1, sink.Find(Serilog.Events.LogEventLevel.Information, "The acquisition rate was changed to 3 s."));
    }

    /// <summary>Invalid thresholds are refused with plain messages and nothing is saved or changed.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void UpdateThresholds_Invalid_ChangesNothing()
    {
        var error = Assert.ThrowsExactly<RequestValidationException>(() => _service.UpdateThresholds(
            new ThresholdSettings { Low = 40, High = 20 },
            new ThresholdSettings { Low = 400, High = 900 }));

        Assert.AreEqual("The low temperature limit must be lower than the high temperature limit.", error.Errors[0]);
        Assert.AreEqual(0, _store.SaveCount);
        Assert.AreEqual(21.0, _service.Current.Temperature.Low);
        Assert.IsEmpty(_changes);
    }

    /// <summary>The acquisition rate must be 1 to 5 seconds.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="seconds">A test input; see the DataRow attributes.</param>
    /// <param name="valid">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(1, true)]
    [DataRow(5, true)]
    [DataRow(0, false)]
    [DataRow(6, false)]
    public void UpdateRate_IsChecked(int seconds, bool valid)
    {
        if (valid)
        {
            Assert.AreEqual(seconds, _service.UpdateRate(seconds).AcquisitionRateSeconds);
            Assert.AreEqual(seconds, _service.Current.AcquisitionRateSeconds);
        }
        else
        {
            Assert.ThrowsExactly<RequestValidationException>(() => _service.UpdateRate(seconds));
            Assert.AreEqual(1, _service.Current.AcquisitionRateSeconds);
        }
    }

    /// <summary>Each graph window must be 30 minutes, 1 hour or 3 hours, and a graph that is left out keeps its window.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void UpdateGraphWindow_IsCheckedAndIndependent()
    {
        var first = _service.UpdateGraphWindow(30, null);
        Assert.AreEqual(30, first.Display.TemperatureWindowMinutes);
        Assert.AreEqual(60, first.Display.PressureWindowMinutes);

        var second = _service.UpdateGraphWindow(null, 180);
        Assert.AreEqual(30, second.Display.TemperatureWindowMinutes);
        Assert.AreEqual(180, second.Display.PressureWindowMinutes);

        Assert.ThrowsExactly<RequestValidationException>(() => _service.UpdateGraphWindow(90, null));
        Assert.ThrowsExactly<RequestValidationException>(() => _service.UpdateGraphWindow(null, 90));
        Assert.ThrowsExactly<RequestValidationException>(() => _service.UpdateGraphWindow(null, null));
        Assert.AreEqual(30, _service.Current.Display.TemperatureWindowMinutes);
        Assert.AreEqual(180, _service.Current.Display.PressureWindowMinutes);
    }

    /// <summary>Serial parameters are checked and remembered for the next start (FR-CONN-06).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void UpdateConnection_IsCheckedAndRemembered()
    {
        _service.UpdateConnection(new ConnectionSettings { PortName = "COM15", BaudRate = 9600, DataBits = 8 });

        Assert.AreEqual("COM15", _store.Saved!.Connection.PortName);
        Assert.ThrowsExactly<RequestValidationException>(() => _service.UpdateConnection(new ConnectionSettings { PortName = "COM1", BaudRate = 0 }));
        Assert.AreEqual("COM15", _service.Current.Connection.PortName);
    }

    /// <summary>Remembering the mode saves it quietly, and an unknown mode is ignored.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void RememberMode_SavesWithoutAnnouncing()
    {
        _service.RememberMode(DeviceMode.Simulation);
        _service.RememberMode(DeviceMode.Unknown);

        Assert.AreEqual(DeviceMode.Simulation, _store.Saved!.Mode);
        Assert.AreEqual(1, _store.SaveCount);
        Assert.IsEmpty(_changes);
    }

    /// <summary>Reset writes the defaults and announces them (FR-CFG-03).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Reset_RestoresTheDefaults()
    {
        _service.UpdateRate(4);

        var result = _service.Reset();

        Assert.AreEqual(1, result.AcquisitionRateSeconds);
        Assert.AreEqual(1, _service.Current.AcquisitionRateSeconds);
        Assert.AreEqual(1, _store.Saved!.AcquisitionRateSeconds);
        Assert.AreEqual(1, _changes.Last().AcquisitionRateSeconds);
    }

    /// <summary>Reset keeps the stored mode, because it sends nothing to the device (FR-CFG-03).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Reset_KeepsTheStoredMode()
    {
        _service.RememberMode(DeviceMode.Simulation);
        _service.UpdateRate(4);

        var result = _service.Reset();

        Assert.AreEqual(1, result.AcquisitionRateSeconds);
        foreach (var settings in new[] { result, _service.Current, _store.Saved!, _changes.Last() })
        {
            Assert.AreEqual(DeviceMode.Simulation, settings.Mode);
        }
    }

    /// <summary>Reset keeps the port settings and restores everything else (FR-CFG-03).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Reset_KeepsThePortSettings()
    {
        _service.UpdateConnection(new ConnectionSettings { PortName = "COM15", BaudRate = 19200, DataBits = 7, Parity = Parity.Even, StopBits = StopBits.Two });
        _service.UpdateRate(4);
        _service.UpdateGraphWindow(30, 180);

        var result = _service.Reset();

        Assert.AreEqual(1, result.AcquisitionRateSeconds);
        Assert.AreEqual(60, result.Display.TemperatureWindowMinutes);
        Assert.AreEqual(60, result.Display.PressureWindowMinutes);
        foreach (var settings in new[] { result, _service.Current, _store.Saved!, _changes.Last() })
        {
            Assert.AreEqual("COM15", settings.Connection.PortName);
            Assert.AreEqual(19200, settings.Connection.BaudRate);
            Assert.AreEqual(7, settings.Connection.DataBits);
            Assert.AreEqual(Parity.Even, settings.Connection.Parity);
            Assert.AreEqual(StopBits.Two, settings.Connection.StopBits);
        }
    }

    /// <summary>Callers get a copy, so changing it does not change the live settings.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Current_IsACopy()
    {
        var copy = _service.Current;
        copy.Temperature.High = 99;
        copy.AcquisitionRateSeconds = 4;

        Assert.AreEqual(29.0, _service.Current.Temperature.High);
        Assert.AreEqual(1, _service.Current.AcquisitionRateSeconds);
    }

    /// <summary>A file that cannot be written is an error, and the live settings stay as they were.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void WhenTheFileCannotBeWritten_NothingChanges()
    {
        _store.FailOnSave = true;

        Assert.ThrowsExactly<IOException>(() => _service.UpdateRate(3));

        Assert.AreEqual(1, _service.Current.AcquisitionRateSeconds);
        Assert.IsEmpty(_changes);
    }
}
