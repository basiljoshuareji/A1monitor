namespace A1.Monitor.Core.Device;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Lists the serial ports that exist on this PC (FR-CONN-01, refresh).
/// </summary>
/// <remarks>
/// Behind an interface so API tests do not depend on the machine's ports.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public interface IPortLister
{
    /// <summary>
    /// Reads the current list of port names.
    /// </summary>
    /// <returns>Port names such as COM3, in natural order (COM2 before COM10).</returns>
    /// <Exceptions>None.</Exceptions>
    IReadOnlyList<string> GetPortNames();
}
