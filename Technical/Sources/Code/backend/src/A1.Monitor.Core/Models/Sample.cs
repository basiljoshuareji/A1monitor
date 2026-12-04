namespace A1.Monitor.Core.Models;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// One reading of temperature and pressure, with the limits that were
/// active when it was taken.
/// </summary>
/// <remarks>
/// Stored in the Samples table. The four limits are kept with every sample
/// so the archive can colour a point against the limits of its own time.
/// Pressure is in mbar (the same value as hPa). The in-range flags are set
/// by the backend only; the UI never re-checks limits.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public class Sample
{
    /// <summary>Database key.</summary>
    public long Id { get; set; }

    /// <summary>Time the backend received the reading, in UTC.</summary>
    public DateTime TimestampUtc { get; set; }

    /// <summary>Temperature in degrees Celsius.</summary>
    public double Temperature { get; set; }

    /// <summary>Pressure in mbar (the same value as hPa).</summary>
    public double Pressure { get; set; }

    /// <summary>The device mode when the sample was taken.</summary>
    public DeviceMode Mode { get; set; }

    /// <summary>
    /// True when the live view and the alarms used the user's manual simulation values at this time (from the moment
    /// the user pressed Set in Simulation mode until the user switched back to Runtime). The saved Temperature and
    /// Pressure are still what the device reported.
    /// </summary>
    public bool ManualValues { get; set; }

    /// <summary>True when the temperature was inside its limits.</summary>
    public bool TemperatureInRange { get; set; }

    /// <summary>True when the pressure was inside its limits.</summary>
    public bool PressureInRange { get; set; }

    /// <summary>Temperature low limit active at the time.</summary>
    public double TempLow { get; set; }

    /// <summary>Temperature high limit active at the time.</summary>
    public double TempHigh { get; set; }

    /// <summary>Pressure low limit active at the time.</summary>
    public double PresLow { get; set; }

    /// <summary>Pressure high limit active at the time.</summary>
    public double PresHigh { get; set; }
}
