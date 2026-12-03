using A1.Monitor.Core.Models;

namespace A1.Monitor.Tests.Core;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the in-range check that drives alarms and the green and red colours.
/// </summary>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class ThresholdRangeTests
{
    private static readonly ThresholdRange Range = new(15.0, 50.0);

    /// <summary>The limits themselves count as in range.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="value">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(15.0)]
    [DataRow(30.0)]
    [DataRow(50.0)]
    public void InsideOrOnLimit_IsInRange(double value)
    {
        Assert.IsTrue(Range.IsInRange(value));
        Assert.IsFalse(Range.IsBelowLow(value));
        Assert.IsFalse(Range.IsAboveHigh(value));
    }

    /// <summary>A value below the low limit is out of range and reported as low.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void BelowLow_IsOutOfRange()
    {
        Assert.IsFalse(Range.IsInRange(12.4));
        Assert.IsTrue(Range.IsBelowLow(12.4));
        Assert.IsFalse(Range.IsAboveHigh(12.4));
    }

    /// <summary>A value above the high limit is out of range and reported as high.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void AboveHigh_IsOutOfRange()
    {
        Assert.IsFalse(Range.IsInRange(50.1));
        Assert.IsTrue(Range.IsAboveHigh(50.1));
        Assert.IsFalse(Range.IsBelowLow(50.1));
    }

    /// <summary>A value that is not a number is never in range.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void NotANumber_IsNeverInRange()
    {
        Assert.IsFalse(Range.IsInRange(double.NaN));
    }
}
