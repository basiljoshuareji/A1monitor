namespace A1.Monitor.Core.Models;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The operating mode of the device (or simulator).
/// </summary>
/// <remarks>
/// The software drives only Runtime and Simulation. Calibration is out of
/// scope (removed on 02-Dec-2026), so any other mode that the device reports
/// (for example CALIBRATIONMODE) is shown as Unknown.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public enum DeviceMode
{
    /// <summary>The mode is not known yet or is not one the software drives.</summary>
    Unknown = 0,

    /// <summary>The device reads its real sensors.</summary>
    Runtime = 1,

    /// <summary>The device takes temperature and pressure from the software.</summary>
    Simulation = 2,
}
