namespace A1.Monitor.Core.Device;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The connection state that is always visible to the user (FR-CONN-04).
/// </summary>
//////////////////////////////////////////////////////////////////////////
public enum ConnectionState
{
    /// <summary>No connection is open.</summary>
    Disconnected = 0,

    /// <summary>The port is being opened and the device is being asked for its mode.</summary>
    Connecting = 1,

    /// <summary>The device answered and values are being read.</summary>
    Connected = 2,

    /// <summary>The last connect failed or the connection was lost; see the message.</summary>
    Error = 3,
}
