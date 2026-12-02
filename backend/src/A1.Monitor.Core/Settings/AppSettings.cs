using A1.Monitor.Core.Models;

namespace A1.Monitor.Core.Settings;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// All user settings. This is what is saved to and loaded from settings.json.
/// </summary>
/// <remarks>
/// The built-in defaults come from Default(). The serial settings default to
/// 9600 8N1, the simulator default; they are still to be confirmed.
/// The thresholds (low and high limit of each quantity) live only here and
/// are checked in the backend (decision of 02-Dec-2026): the simulator cannot
/// set or read thresholds, so they are never sent to the device.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public class AppSettings
{
    /// <summary>Serial port parameters.</summary>
    public ConnectionSettings Connection { get; set; } = new();

    /// <summary>The mode to use (the device's real mode wins on connect).</summary>
    public DeviceMode Mode { get; set; } = DeviceMode.Runtime;

    /// <summary>Acquisition (polling) interval in seconds, 1 to 5.</summary>
    public int AcquisitionRateSeconds { get; set; } = 1;

    /// <summary>Temperature limits in degrees Celsius.</summary>
    public ThresholdSettings Temperature { get; set; } = new() { Low = 15.0, High = 50.0 };

    /// <summary>Pressure limits in mbar.</summary>
    public ThresholdSettings Pressure { get; set; } = new() { Low = 300.0, High = 1100.0 };

    /// <summary>The pressure range that maps to 4-20 mA.</summary>
    public CurrentLoopSettings CurrentLoop { get; set; } = new();

    /// <summary>Display options.</summary>
    public DisplaySettings Display { get; set; } = new();

    /// <summary>
    /// Creates a new settings object that holds the built-in defaults.
    /// </summary>
    /// <returns>A fresh AppSettings with default values; never shared between calls.</returns>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    public static AppSettings Default()
    {
        return new AppSettings();
    }

    /// <summary>
    /// Makes an independent copy, so a caller can change it without touching the original.
    /// </summary>
    /// <returns>A deep copy of this settings object.</returns>
    /// <Exceptions>None.</Exceptions>
    public AppSettings Clone()
    {
        return new AppSettings
        {
            Connection = new ConnectionSettings
            {
                PortName = Connection.PortName,
                BaudRate = Connection.BaudRate,
                DataBits = Connection.DataBits,
                Parity = Connection.Parity,
                StopBits = Connection.StopBits,
            },
            Mode = Mode,
            AcquisitionRateSeconds = AcquisitionRateSeconds,
            Temperature = new ThresholdSettings { Low = Temperature.Low, High = Temperature.High },
            Pressure = new ThresholdSettings { Low = Pressure.Low, High = Pressure.High },
            CurrentLoop = new CurrentLoopSettings { LowHpa = CurrentLoop.LowHpa, HighHpa = CurrentLoop.HighHpa },
            Display = new DisplaySettings { GraphWindowMinutes = Display.GraphWindowMinutes },
        };
    }

    /// <summary>
    /// Builds the temperature range from the settings.
    /// </summary>
    /// <returns>The temperature low and high limits.</returns>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    public ThresholdRange TemperatureRange() => new(Temperature.Low, Temperature.High);

    /// <summary>
    /// Builds the pressure range from the settings.
    /// </summary>
    /// <returns>The pressure low and high limits.</returns>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    public ThresholdRange PressureRange() => new(Pressure.Low, Pressure.High);
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Serial port parameters: port, baud rate, data bits, parity, stop bits.
/// </summary>
/// <remarks>
/// An empty port name means that no port has been chosen yet.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public class ConnectionSettings
{
    /// <summary>The COM port name, for example COM3; empty when none is chosen.</summary>
    public string PortName { get; set; } = string.Empty;

    /// <summary>Baud rate (default 9600, to be confirmed).</summary>
    public int BaudRate { get; set; } = 9600;

    /// <summary>Data bits, 5 to 8.</summary>
    public int DataBits { get; set; } = 8;

    /// <summary>Parity.</summary>
    public Parity Parity { get; set; } = Parity.None;

    /// <summary>Stop bits.</summary>
    public StopBits StopBits { get; set; } = StopBits.One;
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A low and a high limit as stored in the settings file.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public class ThresholdSettings
{
    /// <summary>The low limit.</summary>
    public double Low { get; set; }

    /// <summary>The high limit.</summary>
    public double High { get; set; }
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The pressure range that maps linearly to 4-20 mA.
/// </summary>
/// <remarks>
/// A setting rather than a constant because the firmware range is still
/// provisional. Default 300 mbar = 4 mA and 1100 mbar = 20 mA. The names
/// say Hpa because mbar and hPa are the same value.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public class CurrentLoopSettings
{
    /// <summary>The pressure that gives 4 mA.</summary>
    public double LowHpa { get; set; } = 300.0;

    /// <summary>The pressure that gives 20 mA.</summary>
    public double HighHpa { get; set; } = 1100.0;
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Display options that are remembered between sessions.
/// </summary>
//////////////////////////////////////////////////////////////////////////
public class DisplaySettings
{
    /// <summary>Live graph window in minutes: 60, 360 or 720.</summary>
    public int GraphWindowMinutes { get; set; } = 60;
}
