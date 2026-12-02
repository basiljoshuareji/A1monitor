namespace A1.Monitor.Core.Archive;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// One point of the archive graph: one sample, or a bucket of samples.
/// </summary>
/// <remarks>
/// For a single sample the minimum, average and maximum are equal and Count
/// is 1. For a bucket they describe all its samples, so a short spike stays
/// visible. The red or green colour is decided in the backend: the UI uses
/// TemperatureInRange and PressureInRange and never re-checks limits. The
/// four limits are the ones that apply to this point, for the threshold lines.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed record ArchivePoint(
    DateTime TimestampUtc,
    int Count,
    double TemperatureMin,
    double TemperatureAvg,
    double TemperatureMax,
    double PressureMin,
    double PressureAvg,
    double PressureMax,
    bool TemperatureInRange,
    bool PressureInRange,
    double TempLow,
    double TempHigh,
    double PresLow,
    double PresHigh);
