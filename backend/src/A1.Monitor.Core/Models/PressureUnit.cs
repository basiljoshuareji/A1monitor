namespace A1.Monitor.Core.Models;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Pressure unit understood by the device CLI (psi or mbar).
/// </summary>
/// <remarks>
/// The software works in mbar (the same value as hPa, decision of
/// 02-Dec-2026). Psi exists only because the CLI accepts and reports it.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public enum PressureUnit
{
    /// <summary>Millibar, the same value as hectopascal (CLI text: mbar).</summary>
    Mbar = 0,

    /// <summary>Pounds per square inch (CLI text: psi).</summary>
    Psi = 1,
}
