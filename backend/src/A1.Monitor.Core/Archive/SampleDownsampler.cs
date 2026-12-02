using A1.Monitor.Core.Models;

namespace A1.Monitor.Core.Archive;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Reduces a long run of samples to a point budget for the archive graph. Pure logic.
/// </summary>
/// <remarks>
/// With no more samples than the budget, every sample is one point. With
/// more, samples are grouped into time buckets of equal length, empty buckets
/// are skipped (so a gap in the data stays a gap), and each bucket keeps its
/// minimum, average and maximum so spikes stay visible. Zooming in asks for a
/// shorter range with the same budget, so finer detail appears (FR-GRF-06).
/// Colouring (FR-DAT-04): in Stored mode a point is red when any sample in
/// the bucket was out of range when it was stored, and the limits are those of
/// the bucket's first sample. In Current mode a point is red when its minimum
/// is below the current low limit or its maximum is above the current high
/// limit. The input must be sorted by time, oldest first.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public static class SampleDownsampler
{
    /// <summary>
    /// Reduces the samples to at most about maxPoints points.
    /// </summary>
    /// <returns>Points in time order; empty when there are no samples.</returns>
    /// <param name="samples">The samples, sorted by time, oldest first.</param>
    /// <param name="maxPoints">The point budget; at least 1.</param>
    /// <param name="mode">Which limits decide the colour.</param>
    /// <param name="currentTemperature">The current temperature limits (used in Current mode).</param>
    /// <param name="currentPressure">The current pressure limits (used in Current mode).</param>
    /// <Exceptions>
    /// ArgumentNullException when an argument is null. ArgumentOutOfRangeException when maxPoints is below 1.
    /// </Exceptions>
    public static IReadOnlyList<ArchivePoint> Downsample(
        IReadOnlyList<Sample> samples,
        int maxPoints,
        ArchiveThresholdMode mode,
        ThresholdRange currentTemperature,
        ThresholdRange currentPressure)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(currentTemperature);
        ArgumentNullException.ThrowIfNull(currentPressure);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPoints, 1);

        var points = new List<ArchivePoint>();
        if (samples.Count == 0)
        {
            return points;
        }

        if (samples.Count <= maxPoints)
        {
            foreach (var sample in samples)
            {
                var single = new Bucket(sample);
                points.Add(single.ToPoint(mode, currentTemperature, currentPressure));
            }

            return points;
        }

        var firstTicks = samples[0].TimestampUtc.Ticks;
        var spanTicks = samples[^1].TimestampUtc.Ticks - firstTicks;
        var bucketTicks = (spanTicks / maxPoints) + 1;

        Bucket? current = null;
        long currentIndex = -1;
        foreach (var sample in samples)
        {
            var index = (sample.TimestampUtc.Ticks - firstTicks) / bucketTicks;
            if (current is null || index != currentIndex)
            {
                if (current is not null)
                {
                    points.Add(current.ToPoint(mode, currentTemperature, currentPressure));
                }

                current = new Bucket(sample);
                currentIndex = index;
            }
            else
            {
                current.Add(sample);
            }
        }

        if (current is not null)
        {
            points.Add(current.ToPoint(mode, currentTemperature, currentPressure));
        }

        return points;
    }

    // Collects the statistics of one bucket.
    private sealed class Bucket
    {
        private readonly Sample _first;
        private int _count;
        private double _temperatureMin;
        private double _temperatureMax;
        private double _temperatureSum;
        private double _pressureMin;
        private double _pressureMax;
        private double _pressureSum;
        private bool _temperatureAllInRange = true;
        private bool _pressureAllInRange = true;

        public Bucket(Sample first)
        {
            _first = first;
            _temperatureMin = _temperatureMax = first.Temperature;
            _pressureMin = _pressureMax = first.Pressure;
            Add(first, isFirst: true);
        }

        public void Add(Sample sample) => Add(sample, isFirst: false);

        public ArchivePoint ToPoint(ArchiveThresholdMode mode, ThresholdRange currentTemperature, ThresholdRange currentPressure)
        {
            bool temperatureOk;
            bool pressureOk;
            double tempLow, tempHigh, presLow, presHigh;

            if (mode == ArchiveThresholdMode.Stored)
            {
                temperatureOk = _temperatureAllInRange;
                pressureOk = _pressureAllInRange;
                tempLow = _first.TempLow;
                tempHigh = _first.TempHigh;
                presLow = _first.PresLow;
                presHigh = _first.PresHigh;
            }
            else
            {
                temperatureOk = _temperatureMin >= currentTemperature.Low && _temperatureMax <= currentTemperature.High;
                pressureOk = _pressureMin >= currentPressure.Low && _pressureMax <= currentPressure.High;
                tempLow = currentTemperature.Low;
                tempHigh = currentTemperature.High;
                presLow = currentPressure.Low;
                presHigh = currentPressure.High;
            }

            return new ArchivePoint(
                _first.TimestampUtc,
                _count,
                _temperatureMin,
                _temperatureSum / _count,
                _temperatureMax,
                _pressureMin,
                _pressureSum / _count,
                _pressureMax,
                temperatureOk,
                pressureOk,
                tempLow,
                tempHigh,
                presLow,
                presHigh);
        }

        private void Add(Sample sample, bool isFirst)
        {
            _count++;
            _temperatureSum += sample.Temperature;
            _pressureSum += sample.Pressure;
            if (!isFirst)
            {
                _temperatureMin = Math.Min(_temperatureMin, sample.Temperature);
                _temperatureMax = Math.Max(_temperatureMax, sample.Temperature);
                _pressureMin = Math.Min(_pressureMin, sample.Pressure);
                _pressureMax = Math.Max(_pressureMax, sample.Pressure);
            }

            _temperatureAllInRange &= sample.TemperatureInRange;
            _pressureAllInRange &= sample.PressureInRange;
        }
    }
}
