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
/// Simulation is true when any sample of the point was taken while the user's manual
/// simulation values were in use (after Set in Simulation mode, until Runtime mode); the
/// graphs use it to draw a line where that starts and where it ends.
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
    double PresHigh,
    bool Simulation);
