using A1.Monitor.Api.Contracts;
using A1.Monitor.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;

namespace A1.Monitor.Api.Controllers;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Sends manual temperature and pressure to the device in Simulation mode (FR-SIM-01, FR-SIM-02).
/// </summary>
/// <remarks>
/// Route: POST /api/simulation/input. The values flow back through the normal polling,
/// so they drive the graphs and the alarms like any other reading.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[ApiController]
[Route("api/simulation")]
public sealed class SimulationController : ControllerBase
{
    private readonly DeviceSessionService _session;

    /// <summary>
    /// Creates the controller.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="session">The device session.</param>
    /// <Exceptions>None.</Exceptions>
    public SimulationController(DeviceSessionService session)
    {
        _session = session;
    }

    /// <summary>
    /// Sends the manual values to the device.
    /// </summary>
    /// <returns>204 when the device accepted both values.</returns>
    /// <param name="request">The temperature in degrees Celsius and the pressure in mbar.</param>
    /// <param name="cancellationToken">Cancels the commands when the client goes away.</param>
    /// <Exceptions>
    /// 400 when a value is outside the sensor range, 409 when the device is not in Simulation mode or not connected.
    /// </Exceptions>
    [HttpPost("input")]
    public async Task<IActionResult> Input([FromBody] SimulationInputRequest request, CancellationToken cancellationToken)
    {
        await _session.SendSimulationInputAsync(request.Temperature, request.Pressure, cancellationToken);
        return NoContent();
    }
}
