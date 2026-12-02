namespace A1.Monitor.Core.Settings;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Serial port stop bits setting (FR-CONN-01).
/// </summary>
/// <remarks>
/// Defined in Core so the settings model does not depend on System.IO.Ports.
/// The serial device adapter maps it to the framework type.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public enum StopBits
{
    /// <summary>One stop bit.</summary>
    One = 0,

    /// <summary>One and a half stop bits.</summary>
    OnePointFive = 1,

    /// <summary>Two stop bits.</summary>
    Two = 2,
}
