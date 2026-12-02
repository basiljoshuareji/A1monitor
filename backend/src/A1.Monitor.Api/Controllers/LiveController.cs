using A1.Monitor.Api.Contracts;
using A1.Monitor.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;

namespace A1.Monitor.Api.Controllers;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The live state a page needs straight after it loads or reconnects.
/// </summary>
/// <remarks>
/// Route: GET /api/live/state. After this call the page continues with the
/// SignalR events, so it never has to wait for the next sample to show something.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[ApiController]
[Route("api/live")]
public sealed class LiveController : ControllerBase
{
    private readonly DeviceSessionService _session;
    private readonly LiveState _live;

    /// <summary>
    /// Creates the controller.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="session">The device session.</param>
    /// <param name="live">The live state.</param>
    /// <Exceptions>None.</Exceptions>
    public LiveController(DeviceSessionService session, LiveState live)
    {
        _session = session;
        _live = live;
    }

    /// <summary>
    /// Gives the connection status, the newest sample, the active alarms and the database flag.
    /// </summary>
    /// <returns>A consistent copy of the live state.</returns>
    /// <Exceptions>None.</Exceptions>
    [HttpGet("state")]
    public ActionResult<LiveStateResponse> GetState()
    {
        var snapshot = _live.Snapshot();
        return Ok(new LiveStateResponse(_session.Status, snapshot.LatestSample, snapshot.ActiveAlarms, snapshot.DatabaseAvailable));
    }
}
