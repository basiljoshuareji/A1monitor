namespace A1.Monitor.Core.Settings;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Serial port parity setting (FR-CONN-01).
/// </summary>
/// <remarks>
/// Defined in Core so the settings model does not depend on System.IO.Ports.
/// The serial device adapter maps it to the framework type.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public enum Parity
{
    /// <summary>No parity bit.</summary>
    None = 0,

    /// <summary>Odd parity.</summary>
    Odd = 1,

    /// <summary>Even parity.</summary>
    Even = 2,

    /// <summary>Parity bit always set.</summary>
    Mark = 3,

    /// <summary>Parity bit always clear.</summary>
    Space = 4,
}
