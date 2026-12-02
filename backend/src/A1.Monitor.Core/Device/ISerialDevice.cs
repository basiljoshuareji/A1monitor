using A1.Monitor.Core.Settings;

namespace A1.Monitor.Core.Device;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A line-based serial connection to the device or simulator.
/// </summary>
/// <remarks>
/// Lines go in and out without their terminator: the implementation adds
/// the terminator when sending (CR for the real CLI) and removes it when
/// receiving. Everything above this interface talks in whole lines and does
/// not know whether the other end is a real port or the MockDevice.
/// LineReceived can be raised on a background thread, and for the mock it is
/// raised before SendLineAsync returns, so handlers must be re-entrant safe.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public interface ISerialDevice : IDisposable
{
    /// <summary>True while the connection is open.</summary>
    bool IsConnected { get; }

    /// <summary>Raised for every complete line received, without its terminator.</summary>
    event Action<string>? LineReceived;

    /// <summary>Raised when the connection is lost without a disconnect request; the text says why.</summary>
    event Action<string>? ConnectionLost;

    /// <summary>
    /// Opens the connection.
    /// </summary>
    /// <returns>A task that finishes when the connection is open.</returns>
    /// <param name="settings">The serial port parameters.</param>
    /// <param name="cancellationToken">Cancels the attempt.</param>
    /// <Exceptions>
    /// DeviceException (with a friendly message) when the port cannot be opened. InvalidOperationException when already connected.
    /// </Exceptions>
    Task ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes the connection and releases the port.
    /// </summary>
    /// <returns>A task that finishes when the port is released. Safe to call when not connected.</returns>
    /// <Exceptions>
    /// None.
    /// </Exceptions>
    Task DisconnectAsync();

    /// <summary>
    /// Sends one line to the device.
    /// </summary>
    /// <returns>A task that finishes when the line has been written.</returns>
    /// <param name="line">The line without terminator. It must come from IDeviceProtocol.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <Exceptions>
    /// DeviceNotConnectedException (or InvalidOperationException for the mock) when not connected. DeviceException when the write fails because the port was lost.
    /// </Exceptions>
    Task SendLineAsync(string line, CancellationToken cancellationToken = default);
}
