using A1.Monitor.Core.Models;
using A1.Monitor.Core.Settings;

namespace A1.Monitor.Tests.Core;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the built-in default settings (FR-CFG-01).
/// </summary>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class AppSettingsTests
{
    /// <summary>The defaults match the values in specs.md.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Default_HoldsTheDocumentedValues()
    {
        var settings = AppSettings.Default();

        Assert.AreEqual(DeviceMode.Runtime, settings.Mode);
        Assert.AreEqual(1, settings.AcquisitionRateSeconds);
        Assert.AreEqual(15.0, settings.Temperature.Low);
        Assert.AreEqual(50.0, settings.Temperature.High);
        Assert.AreEqual(300.0, settings.Pressure.Low);
        Assert.AreEqual(1100.0, settings.Pressure.High);
        Assert.AreEqual(60, settings.Display.TemperatureWindowMinutes);
        Assert.AreEqual(60, settings.Display.PressureWindowMinutes);
        Assert.AreEqual(9600, settings.Connection.BaudRate);
        Assert.AreEqual(8, settings.Connection.DataBits);
        Assert.AreEqual(Parity.None, settings.Connection.Parity);
        Assert.AreEqual(StopBits.One, settings.Connection.StopBits);
    }

    /// <summary>The defaults are valid, and each call returns a separate object.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Default_IsValidAndNotShared()
    {
        var first = AppSettings.Default();
        var second = AppSettings.Default();
        first.Temperature.High = 99;

        Assert.IsTrue(SettingsValidator.Validate(second).IsValid);
        Assert.AreEqual(50.0, second.Temperature.High);
    }

    /// <summary>The range helpers reflect the settings.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Ranges_FollowTheSettings()
    {
        var settings = AppSettings.Default();

        Assert.AreEqual(new ThresholdRange(15.0, 50.0), settings.TemperatureRange());
        Assert.AreEqual(new ThresholdRange(300.0, 1100.0), settings.PressureRange());
    }
}
