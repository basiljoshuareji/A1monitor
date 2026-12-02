using A1.Monitor.Core.Models;
using A1.Monitor.Core.Samples;
using A1.Monitor.Core.Settings;

namespace A1.Monitor.Tests.Core;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests that a sample carries the right flags, the mA value and the limits of its time.
/// </summary>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class SampleBuilderTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 9, 15, 3, DateTimeKind.Utc);

    /// <summary>A normal reading is in range, with the mA value from the pressure.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public void NormalReading_IsInRange()
    {
        var sample = SampleBuilder.Build(Now, 24.8, 650.0, DeviceMode.Runtime, AppSettings.Default());

        Assert.AreEqual(Now, sample.TimestampUtc);
        Assert.AreEqual(24.8, sample.Temperature);
        Assert.AreEqual(650.0, sample.Pressure);
        Assert.AreEqual(11.0, sample.CurrentMa, 1e-9);
        Assert.AreEqual(DeviceMode.Runtime, sample.Mode);
        Assert.IsTrue(sample.TemperatureInRange);
        Assert.IsTrue(sample.PressureInRange);
    }

    /// <summary>The four limits that were active are stored on the sample.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public void TheActiveLimits_AreStoredOnTheSample()
    {
        var settings = AppSettings.Default();
        settings.Temperature = new ThresholdSettings { Low = 20, High = 30 };
        settings.Pressure = new ThresholdSettings { Low = 400, High = 900 };

        var sample = SampleBuilder.Build(Now, 25, 650, DeviceMode.Simulation, settings);

        Assert.AreEqual(20.0, sample.TempLow);
        Assert.AreEqual(30.0, sample.TempHigh);
        Assert.AreEqual(400.0, sample.PresLow);
        Assert.AreEqual(900.0, sample.PresHigh);
        Assert.AreEqual(DeviceMode.Simulation, sample.Mode);
    }

    /// <summary>Values outside the user's limits clear the flags, and values on a limit stay in range.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    [DataRow(12.4, 650.0, false, true)]
    [DataRow(55.0, 650.0, false, true)]
    [DataRow(25.0, 250.0, true, false)]
    [DataRow(25.0, 1150.0, true, false)]
    [DataRow(15.0, 300.0, true, true)]
    [DataRow(50.0, 1100.0, true, true)]
    public void Flags_FollowTheLimits(double temperature, double pressure, bool temperatureOk, bool pressureOk)
    {
        var sample = SampleBuilder.Build(Now, temperature, pressure, DeviceMode.Runtime, AppSettings.Default());

        Assert.AreEqual(temperatureOk, sample.TemperatureInRange);
        Assert.AreEqual(pressureOk, sample.PressureInRange);
    }

    /// <summary>A pressure outside the 4-20 mA range is limited to a legal loop current.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public void MilliampsAreClamped()
    {
        var low = SampleBuilder.Build(Now, 25, 100, DeviceMode.Runtime, AppSettings.Default());
        var high = SampleBuilder.Build(Now, 25, 1500, DeviceMode.Runtime, AppSettings.Default());

        Assert.AreEqual(4.0, low.CurrentMa, 1e-9);
        Assert.AreEqual(20.0, high.CurrentMa, 1e-9);
    }

    /// <summary>The 4-20 mA range from the settings is used, not a fixed one.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public void MilliampsUseTheConfiguredRange()
    {
        var settings = AppSettings.Default();
        settings.CurrentLoop = new CurrentLoopSettings { LowHpa = 400, HighHpa = 900 };

        var sample = SampleBuilder.Build(Now, 25, 650, DeviceMode.Runtime, settings);

        Assert.AreEqual(12.0, sample.CurrentMa, 1e-9);
    }

    /// <summary>Bad input is refused.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public void BadInput_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => SampleBuilder.Build(Now, 25, 650, DeviceMode.Runtime, null!));
        Assert.ThrowsExactly<ArgumentException>(() => SampleBuilder.Build(Now, double.NaN, 650, DeviceMode.Runtime, AppSettings.Default()));
        Assert.ThrowsExactly<ArgumentException>(() => SampleBuilder.Build(Now, 25, double.NaN, DeviceMode.Runtime, AppSettings.Default()));
    }
}
