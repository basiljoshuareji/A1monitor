using A1.Monitor.Core.Models;

namespace A1.Monitor.Core.Device;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// What the UI needs to know about the connection: state, the device's
/// real mode, the port in use and a friendly message for errors.
/// </summary>
/// <remarks>
/// Message is plain words for the user (for example "The port COM3 could not
/// be opened.") and is null when there is nothing to report. DeviceAnswering is
/// false while the port is open (State is Connected) but the device does not
/// answer, for example because the simulator was disconnected on its side; the
/// UI then shows DISCONNECTED, and the app resumes by itself when the device
/// answers again.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed record ConnectionStatus(ConnectionState State, DeviceMode Mode, string? PortName, string? Message, bool DeviceAnswering = true)
{
    /// <summary>The status before anything has happened.</summary>
    public static ConnectionStatus Initial { get; } = new(ConnectionState.Disconnected, DeviceMode.Unknown, null, null);
}
