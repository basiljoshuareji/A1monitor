using A1.Monitor.Api.Contracts;
using A1.Monitor.Core.Device;
using A1.Monitor.Core.Settings;
using A1.Monitor.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;

namespace A1.Monitor.Api.Controllers;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Ports, connect, disconnect and the connection state (FR-CONN-01, FR-CONN-03, FR-CONN-04).
/// </summary>
/// <remarks>
/// Routes: GET /api/connection/ports, GET /api/connection/state,
/// POST /api/connection/connect, POST /api/connection/disconnect.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[ApiController]
[Route("api/connection")]
public sealed class ConnectionController : ControllerBase
{
    private readonly DeviceSessionService _session;
    private readonly SettingsService _settings;
    private readonly IPortLister _ports;

    /// <summary>
    /// Creates the controller.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="session">The device session.</param>
    /// <param name="settings">The settings service.</param>
    /// <param name="ports">Lists the serial ports.</param>
    /// <Exceptions>None.</Exceptions>
    public ConnectionController(DeviceSessionService session, SettingsService settings, IPortLister ports)
    {
        _session = session;
        _settings = settings;
        _ports = ports;
    }

    /// <summary>
    /// Lists the serial ports on this PC. The UI calls it again for "Refresh".
    /// </summary>
    /// <returns>The port names, for example ["COM1","COM14","COM15"].</returns>
    /// <Exceptions>None.</Exceptions>
    [HttpGet("ports")]
    public ActionResult<IReadOnlyList<string>> GetPorts() => Ok(_ports.GetPortNames());

    /// <summary>
    /// Gives the current connection state, the device's mode and any error message.
    /// </summary>
    /// <returns>The connection status.</returns>
    /// <Exceptions>None.</Exceptions>
    [HttpGet("state")]
    public ActionResult<ConnectionStatus> GetState() => Ok(_session.Status);

    /// <summary>
    /// Connects to the device. Fields that are left out use the saved values.
    /// </summary>
    /// <returns>The connection status after the device answered.</returns>
    /// <param name="request">Optional port parameters.</param>
    /// <param name="cancellationToken">Cancels the attempt when the client goes away.</param>
    /// <Exceptions>
    /// 400 for bad parameters, 409 when already connected or the port cannot be opened, 504 when the device does not answer.
    /// </Exceptions>
    [HttpPost("connect")]
    public async Task<ActionResult<ConnectionStatus>> Connect([FromBody] ConnectRequest? request, CancellationToken cancellationToken)
    {
        var saved = _settings.Current.Connection;
        var connection = new ConnectionSettings
        {
            PortName = request?.PortName ?? saved.PortName,
            BaudRate = request?.BaudRate ?? saved.BaudRate,
            DataBits = request?.DataBits ?? saved.DataBits,
            Parity = request?.Parity ?? saved.Parity,
            StopBits = request?.StopBits ?? saved.StopBits,
        };

        await _session.ConnectAsync(connection, cancellationToken);
        return Ok(_session.Status);
    }

    /// <summary>
    /// Disconnects and releases the port. Safe to call when not connected.
    /// </summary>
    /// <returns>The connection status.</returns>
    /// <param name="cancellationToken">Cancels the wait for a running command.</param>
    /// <Exceptions>None.</Exceptions>
    [HttpPost("disconnect")]
    public async Task<ActionResult<ConnectionStatus>> Disconnect(CancellationToken cancellationToken)
    {
        await _session.DisconnectAsync(cancellationToken);
        return Ok(_session.Status);
    }
}
