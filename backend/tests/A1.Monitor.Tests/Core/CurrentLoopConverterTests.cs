using A1.Monitor.Core.Conversion;

namespace A1.Monitor.Tests.Core;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the pressure to 4-20 mA conversion (FR-ACQ-02).
/// </summary>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class CurrentLoopConverterTests
{
    /// <summary>The default range gives 4 mA, 11 mA and 20 mA at 300, 650 and 1100.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    [DataRow(300.0, 4.0)]
    [DataRow(650.0, 11.0)]
    [DataRow(700.0, 12.0)]
    [DataRow(1100.0, 20.0)]
    public void DefaultRange_MapsLinearly(double pressure, double expectedMa)
    {
        Assert.AreEqual(expectedMa, CurrentLoopConverter.ToMilliamps(pressure, 300, 1100), 1e-9);
    }

    /// <summary>A pressure outside the range is clamped to a legal loop current.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    [DataRow(0.0, 4.0)]
    [DataRow(299.9, 4.0)]
    [DataRow(1100.1, 20.0)]
    [DataRow(5000.0, 20.0)]
    public void OutsideRange_IsClamped(double pressure, double expectedMa)
    {
        Assert.AreEqual(expectedMa, CurrentLoopConverter.ToMilliamps(pressure, 300, 1100), 1e-9);
    }

    /// <summary>A different range (the example 400 to 900) maps its own ends to 4 and 20 mA.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public void CustomRange_UsesItsOwnEnds()
    {
        Assert.AreEqual(4.0, CurrentLoopConverter.ToMilliamps(400, 400, 900), 1e-9);
        Assert.AreEqual(12.0, CurrentLoopConverter.ToMilliamps(650, 400, 900), 1e-9);
        Assert.AreEqual(20.0, CurrentLoopConverter.ToMilliamps(900, 400, 900), 1e-9);
    }

    /// <summary>A range whose low end is not below its high end is refused.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    [DataRow(1100.0, 300.0)]
    [DataRow(500.0, 500.0)]
    public void BadRange_Throws(double low, double high)
    {
        Assert.ThrowsExactly<ArgumentException>(() => CurrentLoopConverter.ToMilliamps(650, low, high));
    }

    /// <summary>A pressure that is not a real number is refused instead of hidden.</summary>
    /// <returns>Nothing.</returns>
    [TestMethod]
    public void NotANumber_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => CurrentLoopConverter.ToMilliamps(double.NaN, 300, 1100));
        Assert.ThrowsExactly<ArgumentException>(() => CurrentLoopConverter.ToMilliamps(double.PositiveInfinity, 300, 1100));
    }
}
