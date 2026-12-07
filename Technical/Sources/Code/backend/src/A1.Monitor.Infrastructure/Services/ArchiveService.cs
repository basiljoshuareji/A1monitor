using A1.Monitor.Core.Archive;
using A1.Monitor.Core.Data;
using A1.Monitor.Core.Errors;

namespace A1.Monitor.Infrastructure.Services;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Answers archive queries: stored samples for a time range, reduced to a
/// point budget and coloured in the backend (FR-DAT-03, FR-DAT-04, FR-DAT-06).
/// </summary>
/// <remarks>
/// Zooming in calls this again with a shorter range and the same budget, so
/// finer detail appears (FR-GRF-06). A range with more than MaxRows samples
/// (about five days at 1 s) is refused with a friendly message instead of
/// loading it, to keep memory and time under control.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class ArchiveService
{
    /// <summary>The point budget when the caller gives none.</summary>
    public const int DefaultMaxPoints = 5000;

    /// <summary>The smallest point budget that is accepted.</summary>
    public const int MinMaxPoints = 10;

    /// <summary>The largest point budget that is accepted.</summary>
    public const int MaxMaxPoints = 20000;

    /// <summary>The most samples that one query may load: the largest number of rows retrieved from the database at a time.</summary>
    public const int MaxRows = 500_000;

    /// <summary>
    /// The earliest start that an archive query accepts: midnight at the start of 1 December 2026
    /// in the local time of this PC, in UTC. The screen uses the same date.
    /// </summary>
    public static readonly DateTime EarliestStartUtc =
        TimeZoneInfo.ConvertTimeToUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Unspecified), TimeZoneInfo.Local);

    /// <summary>
    /// How far the end of a query may be ahead of this PC's clock. The screen never asks for an end
    /// that is later than its own current moment; this small margin only absorbs the difference
    /// between the browser's clock and this one.
    /// </summary>
    public static readonly TimeSpan EndTolerance = TimeSpan.FromMinutes(1);

    private readonly ISampleRepository _samples;
    private readonly SettingsService _settings;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Creates the service.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="samples">Where the samples are read from.</param>
    /// <param name="settings">The settings service (the current limits for Current mode).</param>
    /// <param name="clock">The clock that tells the current moment; the system clock when null.</param>
    /// <Exceptions>
    /// ArgumentNullException when samples or settings is null.
    /// </Exceptions>
    public ArchiveService(ISampleRepository samples, SettingsService settings, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(settings);
        _samples = samples;
        _settings = settings;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>
    /// Reads a time range and reduces it to at most about maxPoints points.
    /// </summary>
    /// <returns>The points, the number of samples that were found, and the echo of the query.</returns>
    /// <param name="fromUtc">Start of the range, in UTC.</param>
    /// <param name="toUtc">End of the range, in UTC.</param>
    /// <param name="maxPoints">The point budget, 10 to 20000.</param>
    /// <param name="mode">Whether the stored or the current limits colour the points.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <Exceptions>
    /// RequestValidationException when the range or the budget is not valid (including a start before 1 December 2026 or an end in the future), or the range holds too many samples.
    /// Database exceptions when the database is not reachable.
    /// </Exceptions>
    public async Task<ArchiveResult> QueryAsync(
        DateTime fromUtc,
        DateTime toUtc,
        int maxPoints,
        ArchiveThresholdMode mode,
        CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();
        if (fromUtc < EarliestStartUtc)
        {
            errors.Add("The start date cannot be before 1 December 2026.");
        }

        if (toUtc <= fromUtc)
        {
            errors.Add("The end time must be after the start time.");
        }

        if (toUtc > _clock.GetUtcNow().UtcDateTime + EndTolerance)
        {
            errors.Add("The end date and time cannot be in the future.");
        }

        if (maxPoints < MinMaxPoints || maxPoints > MaxMaxPoints)
        {
            errors.Add($"The number of points must be between {MinMaxPoints} and {MaxMaxPoints}.");
        }

        if (errors.Count > 0)
        {
            throw new RequestValidationException(errors);
        }

        // if archive query is more than 500_000 rows
        var samples = await _samples.GetRangeAsync(fromUtc, toUtc, MaxRows + 1, cancellationToken);
        if (samples.Count > MaxRows)
        {
            throw new RequestValidationException("The chosen range holds too many readings. Please choose a shorter range (about five days or less).");
        }

        var settings = _settings.Current;
        var points = SampleDownsampler.Downsample(samples, maxPoints, mode, settings.TemperatureRange(), settings.PressureRange());
        return new ArchiveResult(fromUtc, toUtc, mode, samples.Count, points);
    }
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The answer to an archive query.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public sealed record ArchiveResult(
    DateTime FromUtc,
    DateTime ToUtc,
    ArchiveThresholdMode Mode,
    int SampleCount,
    IReadOnlyList<ArchivePoint> Points);
