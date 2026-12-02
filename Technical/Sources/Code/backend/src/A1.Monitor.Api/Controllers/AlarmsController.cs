using A1.Monitor.Core.Models;
using A1.Monitor.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;

namespace A1.Monitor.Api.Controllers;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The active alarms, the alarm history and acknowledging (FR-ALM-02, FR-ALM-03, FR-ALM-04).
/// </summary>
/// <remarks>
/// Routes: GET /api/alarms/active, GET /api/alarms?from=&amp;to=, POST /api/alarms/{id}/ack.
/// Acknowledging hides the banner but keeps the history.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[ApiController]
[Route("api/alarms")]
public sealed class AlarmsController : ControllerBase
{
    private readonly AlarmService _alarms;
    private readonly TimeProvider _time;

    /// <summary>
    /// Creates the controller.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="alarms">The alarm service.</param>
    /// <param name="time">The clock, used for the default range.</param>
    /// <Exceptions>None.</Exceptions>
    public AlarmsController(AlarmService alarms, TimeProvider time)
    {
        _alarms = alarms;
        _time = time;
    }

    /// <summary>
    /// Lists the alarms that are active now.
    /// </summary>
    /// <returns>The active alarms, oldest first.</returns>
    /// <Exceptions>None.</Exceptions>
    [HttpGet("active")]
    public ActionResult<IReadOnlyList<AlarmEvent>> GetActive() => Ok(_alarms.GetActive());

    /// <summary>
    /// Lists the alarm history for a time range.
    /// </summary>
    /// <returns>The alarms that started in the range, newest first.</returns>
    /// <param name="from">Start of the range; default 24 hours ago.</param>
    /// <param name="to">End of the range; default now.</param>
    /// <param name="cancellationToken">Cancels the query when the client goes away.</param>
    /// <Exceptions>
    /// 400 when the end is not after the start; 503 when the database is not available.
    /// </Exceptions>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AlarmEvent>>> GetRange(
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        CancellationToken cancellationToken)
    {
        var end = to ?? _time.GetUtcNow();
        var start = from ?? end.AddHours(-24);
        return Ok(await _alarms.GetRangeAsync(start.UtcDateTime, end.UtcDateTime, cancellationToken));
    }

    /// <summary>
    /// Acknowledges one alarm. The history is kept.
    /// </summary>
    /// <returns>204 when done; 404 when there is no alarm with that number.</returns>
    /// <param name="id">The alarm's number.</param>
    /// <param name="cancellationToken">Cancels the update when the client goes away.</param>
    /// <Exceptions>
    /// 503 when the database is not available.
    /// </Exceptions>
    [HttpPost("{id:long}/ack")]
    public async Task<IActionResult> Acknowledge(long id, CancellationToken cancellationToken)
    {
        if (await _alarms.AcknowledgeAsync(id, cancellationToken))
        {
            return NoContent();
        }

        return NotFound(new ProblemDetails
        {
            Status = StatusCodes.Status404NotFound,
            Title = "Alarm not found.",
            Detail = "There is no alarm with that number.",
        });
    }
}
