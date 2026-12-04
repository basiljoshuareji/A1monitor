using A1.Monitor.Core.Archive;
using A1.Monitor.Core.Models;

namespace A1.Monitor.Tests.Core;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Tests for the archive point budget and the red and green colouring decided in the
/// backend (FR-DAT-03, FR-DAT-04, FR-DAT-06, FR-GRF-06).
/// </summary>
//////////////////////////////////////////////////////////////////////////
[TestClass]
public class SampleDownsamplerTests
{
    private static readonly DateTime T0 = new(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc);
    private static readonly ThresholdRange CurrentTemperature = new(15, 50);
    private static readonly ThresholdRange CurrentPressure = new(300, 1100);

    /// <summary>
    /// Makes a sample that was taken some seconds after T0. The pressure limits are 300 and 1100.
    /// </summary>
    /// <returns>The new sample.</returns>
    /// <param name="seconds">How many seconds after T0 the sample was taken.</param>
    /// <param name="temperature">The temperature in degrees Celsius.</param>
    /// <param name="pressure">The pressure in mbar.</param>
    /// <param name="temperatureOk">The stored flag that tells if the temperature was in range.</param>
    /// <param name="pressureOk">The stored flag that tells if the pressure was in range.</param>
    /// <param name="tempLow">The low temperature limit stored on the sample.</param>
    /// <param name="tempHigh">The high temperature limit stored on the sample.</param>
    /// <param name="manualValues">True when the manual simulation values were in use at that time.</param>
    /// <Exceptions>None.</Exceptions>
    private static Sample Make(int seconds, double temperature = 25, double pressure = 650, bool temperatureOk = true, bool pressureOk = true, double tempLow = 15, double tempHigh = 50, bool manualValues = false)
    {
        return new Sample
        {
            ManualValues = manualValues,
            TimestampUtc = T0.AddSeconds(seconds),
            Temperature = temperature,
            Pressure = pressure,
            TemperatureInRange = temperatureOk,
            PressureInRange = pressureOk,
            TempLow = tempLow,
            TempHigh = tempHigh,
            PresLow = 300,
            PresHigh = 1100,
        };
    }

    /// <summary>
    /// Reduces the samples to points with the current limits of 15 to 50 degrees and 300 to 1100 mbar.
    /// </summary>
    /// <returns>The points of the archive graph.</returns>
    /// <param name="samples">The samples to reduce.</param>
    /// <param name="maxPoints">The most points that may come back.</param>
    /// <param name="mode">Tells if the colour uses the stored flags or the current limits.</param>
    /// <Exceptions>ArgumentNullException when samples is null. ArgumentOutOfRangeException when maxPoints is below 1.</Exceptions>
    private static IReadOnlyList<ArchivePoint> Run(IReadOnlyList<Sample> samples, int maxPoints, ArchiveThresholdMode mode = ArchiveThresholdMode.Stored)
    {
        return SampleDownsampler.Downsample(samples, maxPoints, mode, CurrentTemperature, CurrentPressure);
    }

    /// <summary>No samples give no points.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void NoSamples_GiveNoPoints()
    {
        Assert.IsEmpty(Run(Array.Empty<Sample>(), 100));
    }

    /// <summary>Within the budget every sample is one point with equal minimum, average and maximum.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void WithinTheBudget_EverySampleIsAPoint()
    {
        var samples = new[] { Make(0, 20), Make(1, 30), Make(2, 40) };

        var points = Run(samples, 3);

        Assert.HasCount(3, points);
        Assert.AreEqual(30.0, points[1].TemperatureMin);
        Assert.AreEqual(30.0, points[1].TemperatureAvg);
        Assert.AreEqual(30.0, points[1].TemperatureMax);
        Assert.AreEqual(1, points[1].Count);
        Assert.AreEqual(T0.AddSeconds(1), points[1].TimestampUtc);
    }

    /// <summary>Over the budget, the points stay within the budget and cover all samples.</summary>
    /// <returns>Nothing.</returns>
    /// <param name="sampleCount">A test input; see the DataRow attributes.</param>
    /// <param name="maxPoints">A test input; see the DataRow attributes.</param>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    [DataRow(1000, 100)]
    [DataRow(86400, 5000)]
    [DataRow(101, 100)]
    [DataRow(10, 3)]
    public void OverTheBudget_StaysWithinTheBudget(int sampleCount, int maxPoints)
    {
        var samples = Enumerable.Range(0, sampleCount).Select(i => Make(i, 20 + (i % 10))).ToList();

        var points = Run(samples, maxPoints);

        Assert.IsLessThanOrEqualTo(maxPoints, points.Count);
        Assert.AreEqual(sampleCount, points.Sum(p => p.Count));
        for (var i = 1; i < points.Count; i++)
        {
            Assert.IsGreaterThan(points[i - 1].TimestampUtc, points[i].TimestampUtc);
        }
    }

    /// <summary>A short spike is kept as the bucket's maximum, so it stays visible after reduction.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void ASpike_StaysVisible()
    {
        var samples = Enumerable.Range(0, 1000).Select(i => Make(i, i == 500 ? 90 : 25)).ToList();

        var points = Run(samples, 50);

        Assert.AreEqual(90.0, points.Max(p => p.TemperatureMax));
        Assert.AreEqual(25.0, points.Min(p => p.TemperatureMin));
    }

    /// <summary>The average of a bucket is the mean of its samples.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void BucketAverage_IsTheMean()
    {
        var samples = Enumerable.Range(0, 100).Select(i => Make(i, i)).ToList();

        var points = Run(samples, 10);

        Assert.AreEqual(4950.0 / 100.0, points.Sum(p => p.TemperatureAvg * p.Count) / 100.0, 1e-9);
        Assert.IsTrue(points.All(p => p.TemperatureMin <= p.TemperatureAvg && p.TemperatureAvg <= p.TemperatureMax));
    }

    /// <summary>A gap in the data stays a gap: no bucket reaches across it.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void AGap_IsNotBridged()
    {
        var samples = Enumerable.Range(0, 10).Select(i => Make(i))
            .Concat(Enumerable.Range(1000, 10).Select(i => Make(i)))
            .ToList();

        var points = Run(samples, 4);

        Assert.HasCount(2, points);
        Assert.AreEqual(10, points[0].Count);
        Assert.AreEqual(10, points[1].Count);
    }

    /// <summary>Stored mode: a bucket is red if any sample in it was out of range when it was stored.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void StoredMode_IsRedWhenAnyStoredFlagIsFalse()
    {
        var samples = Enumerable.Range(0, 100).Select(i => Make(i, 25, 650, temperatureOk: i != 42, pressureOk: true)).ToList();

        var points = Run(samples, 10, ArchiveThresholdMode.Stored);

        Assert.HasCount(1, points.Where(p => !p.TemperatureInRange));
        Assert.IsTrue(points.All(p => p.PressureInRange));
    }

    /// <summary>Stored mode: the limits of the point are the ones stored with its first sample.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void StoredMode_UsesTheStoredLimits()
    {
        var samples = new[] { Make(0, tempLow: 10, tempHigh: 60), Make(1, tempLow: 20, tempHigh: 30) };

        var points = Run(samples, 5, ArchiveThresholdMode.Stored);

        Assert.AreEqual(10.0, points[0].TempLow);
        Assert.AreEqual(60.0, points[0].TempHigh);
        Assert.AreEqual(20.0, points[1].TempLow);
        Assert.AreEqual(30.0, points[1].TempHigh);
    }

    /// <summary>Current mode: colour and limits come from the limits set now, not the stored flags.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void CurrentMode_UsesTheCurrentLimits()
    {
        var samples = new[]
        {
            Make(0, temperature: 12, temperatureOk: true),   // stored as fine, but below the current low limit
            Make(1, temperature: 25, temperatureOk: false),  // stored as bad, but inside the current limits
            Make(2, temperature: 55, temperatureOk: true),   // above the current high limit
        };

        var points = Run(samples, 5, ArchiveThresholdMode.Current);

        Assert.IsFalse(points[0].TemperatureInRange);
        Assert.IsTrue(points[1].TemperatureInRange);
        Assert.IsFalse(points[2].TemperatureInRange);
        Assert.IsTrue(points.All(p => p.TempLow == 15 && p.TempHigh == 50 && p.PresLow == 300 && p.PresHigh == 1100));
    }

    /// <summary>Current mode checks a bucket's minimum and maximum, so one bad sample makes the bucket red.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void CurrentMode_ChecksMinimumAndMaximumOfABucket()
    {
        var samples = Enumerable.Range(0, 100).Select(i => Make(i, i == 10 ? 60 : 25)).ToList();

        var points = Run(samples, 10, ArchiveThresholdMode.Current);

        Assert.HasCount(1, points.Where(p => !p.TemperatureInRange));
    }

    /// <summary>Zooming in (a shorter range with the same budget) gives finer detail.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void ZoomingIn_GivesFinerDetail()
    {
        var all = Enumerable.Range(0, 10000).Select(i => Make(i, 20 + (i % 7))).ToList();
        var zoomed = all.Where(s => s.TimestampUtc < T0.AddSeconds(500)).ToList();

        var wide = Run(all, 100);
        var narrow = Run(zoomed, 100);

        Assert.IsGreaterThan(1, wide.Max(p => p.Count));
        Assert.IsLessThan(wide.Max(p => p.Count), narrow.Max(p => p.Count));
        Assert.IsLessThanOrEqualTo(6, narrow.Max(p => p.Count));
    }

    /// <summary>A single sample keeps its flag: a sample taken while manual values were in use is marked, the others are not.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void SingleSamples_KeepTheirManualValuesFlag()
    {
        var points = Run(new[] { Make(0), Make(1, manualValues: true), Make(2) }, 100);

        CollectionAssert.AreEqual(new[] { false, true, false }, points.Select(p => p.Simulation).ToArray());
    }

    /// <summary>A bucket is marked as Simulation when any of its samples was taken while manual values were in use, so the start is never lost.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Bucket_IsSimulation_WhenAnySampleIs()
    {
        var all = Enumerable.Range(0, 1000).Select(i => Make(i, manualValues: i == 500)).ToList();

        var points = Run(all, 10);

        Assert.AreEqual(1, points.Count(p => p.Simulation));
        Assert.IsGreaterThan(1, points.Single(p => p.Simulation).Count);
    }

    /// <summary>A bucket of ordinary samples is not marked.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void Bucket_IsNotSimulation_WhenNoSampleUsedManualValues()
    {
        var all = Enumerable.Range(0, 1000).Select(i => Make(i)).ToList();

        Assert.IsFalse(Run(all, 10).Any(p => p.Simulation));
    }

    /// <summary>Bad arguments are refused.</summary>
    /// <returns>Nothing.</returns>
    /// <Exceptions>None.</Exceptions>
    [TestMethod]
    public void BadArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Run(new[] { Make(0) }, 0));
        Assert.ThrowsExactly<ArgumentNullException>(() => SampleDownsampler.Downsample(null!, 10, ArchiveThresholdMode.Stored, CurrentTemperature, CurrentPressure));
        Assert.ThrowsExactly<ArgumentNullException>(() => SampleDownsampler.Downsample(Array.Empty<Sample>(), 10, ArchiveThresholdMode.Stored, null!, CurrentPressure));
    }
}
