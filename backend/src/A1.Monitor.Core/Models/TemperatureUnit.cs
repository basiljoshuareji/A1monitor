namespace A1.Monitor.Core.Models;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Temperature unit understood by the device CLI (C or F).
/// </summary>
/// <remarks>
/// The software works in Celsius. Fahrenheit exists only because the CLI
/// accepts and reports it.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public enum TemperatureUnit
{
    /// <summary>Degrees Celsius (CLI text: C).</summary>
    Celsius = 0,

    /// <summary>Degrees Fahrenheit (CLI text: F).</summary>
    Fahrenheit = 1,
}
