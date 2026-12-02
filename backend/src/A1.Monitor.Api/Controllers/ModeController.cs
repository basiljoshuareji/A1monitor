using A1.Monitor.Api.Contracts;
using A1.Monitor.Core.Device;
using A1.Monitor.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;

namespace A1.Monitor.Api.Controllers;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Sets the device mode, Runtime or Simulation, and reads it back (FR-MODE-01, FR-MODE-02).
/// </summary>
/// <remarks>
/// Route: PUT /api/mode. Calibration is out of scope, so no other mode can be set.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[ApiController]
[Route("api/mode")]
public sealed class ModeController : ControllerBase
{
    private readonly DeviceSessionService _session;

    /// <summary>
    /// Creates the controller.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="session">The device session.</param>
    /// <Exceptions>None.</Exceptions>
    public ModeController(DeviceSessionService session)
    {
        _session = session;
    }

    /// <summary>
    /// Asks the device to change mode and returns the mode that it confirmed.
    /// </summary>
    /// <returns>The connection status with the confirmed mode.</returns>
    /// <param name="request">The wanted mode.</param>
    /// <param name="cancellationToken">Cancels the command when the client goes away.</param>
    /// <Exceptions>
    /// 400 for a mode that cannot be set, 409 when not connected or the device refuses, 504 when it does not answer.
    /// </Exceptions>
    [HttpPut]
    public async Task<ActionResult<ConnectionStatus>> SetMode([FromBody] ModeRequest request, CancellationToken cancellationToken)
    {
        await _session.SetModeAsync(request.Mode, cancellationToken);
        return Ok(_session.Status);
    }
}
