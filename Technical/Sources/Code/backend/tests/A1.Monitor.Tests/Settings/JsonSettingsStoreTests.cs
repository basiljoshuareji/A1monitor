using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;
using A1.Monitor.Infrastructure.Settings;
using Serilog;

namespace A1.Monitor.Tests.Settings;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for saving and loading settings.json (FR-CFG-01, FR-CFG-04 to FR-CFG-06).
/// </summary>
/// <remarks>
/// Every test uses its own temporary folder, which is deleted afterwards.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class JsonSettingsStoreTests
{
    private string _folder = string.Empty;
    private string _path = string.Empty;

    /// <summary>Creates a fresh temporary folder for one test.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestInitialize]
    public void Setup()
    {
        _folder = Path.Combine(Path.GetTempPath(), "A1MonitorTests", Guid.NewGuid().ToString("N"));
        _path = Path.Combine(_folder, "settings.json");
    }

    /// <summary>Deletes the temporary folder.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>
    /// Makes a settings store for the temporary file path, with a logger that writes nowhere.
    /// </summary>
    /// <returns>The new store.</returns>
    /// <Exceptions>None.</Exceptions>
    private JsonSettingsStore CreateStore() => new(_path, new LoggerConfiguration().CreateLogger());

    /// <summary>A missing file is a normal first run: defaults and no warning.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Load_MissingFile_GivesDefaultsWithoutWarning()
    {
        var result = CreateStore().Load();

        Assert.IsTrue(result.UsedDefaults);
        Assert.IsNull(result.Warning);
        Assert.AreEqual(1, result.Settings.AcquisitionRateSeconds);
    }

    /// <summary>Saved settings come back unchanged.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void SaveThenLoad_RoundTrips()
    {
        var store = CreateStore();
        var settings = AppSettings.Default();
        settings.Mode = DeviceMode.Simulation;
        settings.AcquisitionRateSeconds = 3;
        settings.Temperature.High = 40.5;
        settings.Pressure.Low = 400;
        settings.Pressure.High = 900;
        settings.Display.TemperatureWindowMinutes = 30;
        settings.Display.PressureWindowMinutes = 180;
        settings.Connection.PortName = "COM7";
        settings.Connection.BaudRate = 19200;
        settings.Connection.Parity = Parity.Even;
        settings.Connection.StopBits = StopBits.Two;

        store.Save(settings);
        var result = store.Load();

        Assert.IsFalse(result.UsedDefaults);
        Assert.IsNull(result.Warning);
        Assert.AreEqual(DeviceMode.Simulation, result.Settings.Mode);
        Assert.AreEqual(3, result.Settings.AcquisitionRateSeconds);
        Assert.AreEqual(40.5, result.Settings.Temperature.High);
        Assert.AreEqual(400.0, result.Settings.Pressure.Low);
        Assert.AreEqual(900.0, result.Settings.Pressure.High);
        Assert.AreEqual(30, result.Settings.Display.TemperatureWindowMinutes);
        Assert.AreEqual(180, result.Settings.Display.PressureWindowMinutes);
        Assert.AreEqual("COM7", result.Settings.Connection.PortName);
        Assert.AreEqual(19200, result.Settings.Connection.BaudRate);
        Assert.AreEqual(Parity.Even, result.Settings.Connection.Parity);
        Assert.AreEqual(StopBits.Two, result.Settings.Connection.StopBits);
    }

    /// <summary>A file from an older version, with one graph window, still loads; both graph windows are then the default.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Load_FileWithTheOldGraphWindow_StillLoads()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(_path, "{ \"acquisitionRateSeconds\": 3, \"display\": { \"graphWindowMinutes\": 180 } }");

        var result = CreateStore().Load();

        Assert.IsFalse(result.UsedDefaults);
        Assert.AreEqual(3, result.Settings.AcquisitionRateSeconds);
        Assert.AreEqual(60, result.Settings.Display.TemperatureWindowMinutes);
        Assert.AreEqual(60, result.Settings.Display.PressureWindowMinutes);
    }

    /// <summary>The file is readable JSON with camelCase names and enum text.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void SavedFile_IsHumanReadable()
    {
        var settings = AppSettings.Default();
        settings.AcquisitionRateSeconds = 3;
        settings.Connection.Parity = Parity.Even;

        CreateStore().Save(settings);
        var text = File.ReadAllText(_path);

        StringAssert.Contains(text, "\"acquisitionRateSeconds\": 3");
        StringAssert.Contains(text, "\"parity\": \"Even\"");
        StringAssert.Contains(text, "\"mode\": \"Runtime\"");
        StringAssert.Contains(text, Environment.NewLine);
    }

    /// <summary>Saving creates the folder, leaves no temporary file, and can overwrite.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Save_CreatesFolder_AndLeavesNoTemporaryFile()
    {
        var store = CreateStore();

        store.Save(AppSettings.Default());
        var changed = AppSettings.Default();
        changed.AcquisitionRateSeconds = 4;
        store.Save(changed);

        Assert.AreEqual(4, store.Load().Settings.AcquisitionRateSeconds);
        CollectionAssert.AreEqual(new[] { _path }, Directory.GetFiles(_folder));
    }

    /// <summary>Text that is not JSON gives the defaults and a warning, and does not throw.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="content">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow("{ this is not json")]
    [DataRow("")]
    [DataRow("null")]
    [DataRow("[1, 2, 3]")]
    public void Load_CorruptFile_GivesDefaultsAndWarning(string content)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(_path, content);

        var result = CreateStore().Load();

        Assert.IsTrue(result.UsedDefaults);
        Assert.IsNotNull(result.Warning);
        Assert.AreEqual(50.0, result.Settings.Temperature.High);
    }

    /// <summary>Valid JSON with impossible values is treated like a corrupt file.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Load_InvalidValues_GivesDefaultsAndWarning()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(_path, "{ \"acquisitionRateSeconds\": 99 }");

        var result = CreateStore().Load();

        Assert.IsTrue(result.UsedDefaults);
        Assert.IsNotNull(result.Warning);
        Assert.AreEqual(1, result.Settings.AcquisitionRateSeconds);
    }

    /// <summary>A file with only some fields keeps the defaults for the rest.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Load_PartialFile_KeepsDefaultsForMissingFields()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(_path, "{ \"acquisitionRateSeconds\": 2 }");

        var result = CreateStore().Load();

        Assert.IsFalse(result.UsedDefaults);
        Assert.AreEqual(2, result.Settings.AcquisitionRateSeconds);
        Assert.AreEqual(50.0, result.Settings.Temperature.High);
    }

    /// <summary>Reset writes the defaults to the file and returns them (FR-CFG-03).</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Reset_WritesTheDefaults()
    {
        var store = CreateStore();
        var changed = AppSettings.Default();
        changed.AcquisitionRateSeconds = 5;
        store.Save(changed);

        var defaults = store.Reset();
        var loaded = store.Load();

        Assert.AreEqual(1, defaults.AcquisitionRateSeconds);
        Assert.IsFalse(loaded.UsedDefaults);
        Assert.AreEqual(1, loaded.Settings.AcquisitionRateSeconds);
    }

    /// <summary>Bad arguments are programming errors.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void BadArguments_Throw()
    {
        var logger = new LoggerConfiguration().CreateLogger();

        Assert.ThrowsExactly<ArgumentNullException>(() => CreateStore().Save(null!));
        Assert.ThrowsExactly<ArgumentException>(() => new JsonSettingsStore(" ", logger));
        Assert.ThrowsExactly<ArgumentNullException>(() => new JsonSettingsStore(_path, null!));
    }

    /// <summary>The default path is inside the user's application data folder.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void DefaultFilePath_IsUnderAppData()
    {
        var path = JsonSettingsStore.DefaultFilePath();

        StringAssert.EndsWith(path, Path.Combine("A1Monitor", "settings.json"));
    }
}
