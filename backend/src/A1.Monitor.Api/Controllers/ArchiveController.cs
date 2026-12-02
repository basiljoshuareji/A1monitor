using A1.Monitor.Core.Archive;
using A1.Monitor.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;

namespace A1.Monitor.Api.Controllers;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Archived data for a chosen date and time range (FR-DAT-03, FR-DAT-04, FR-DAT-06).
/// </summary>
/// <remarks>
/// Route: GET /api/archive/samples?from=&amp;to=&amp;maxPoints=&amp;thresholds=stored|current.
/// The answer is reduced to the point budget, and the red or green colour is decided in
/// the backend. Zooming in calls it again with a shorter range.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[ApiController]
[Route("api/archive")]
public sealed class ArchiveController : ControllerBase
{
    private readonly ArchiveService _archive;

    /// <summary>
    /// Creates the controller.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="archive">The archive service.</param>
    /// <Exceptions>None.</Exceptions>
    public ArchiveController(ArchiveService archive)
    {
        _archive = archive;
    }

    /// <summary>
    /// Reads a time range and reduces it to a point budget.
    /// </summary>
    /// <returns>The points, the number of samples found and an echo of the query.</returns>
    /// <param name="from">Start of the range (an ISO date and time; a missing offset means UTC).</param>
    /// <param name="to">End of the range.</param>
    /// <param name="maxPoints">The point budget, 10 to 20000; default 5000.</param>
    /// <param name="thresholds">stored (the limits active when each sample was saved) or current (the limits set now).</param>
    /// <param name="cancellationToken">Cancels the query when the client goes away.</param>
    /// <Exceptions>
    /// 400 for a bad range, budget or mode, or a range with too many samples; 503 when the database is not available.
    /// </Exceptions>
    [HttpGet("samples")]
    public async Task<ActionResult<ArchiveResult>> GetSamples(
        [FromQuery] DateTimeOffset from,
        [FromQuery] DateTimeOffset to,
        [FromQuery] int maxPoints = ArchiveService.DefaultMaxPoints,
        [FromQuery] ArchiveThresholdMode thresholds = ArchiveThresholdMode.Stored,
        CancellationToken cancellationToken = default)
    {
        var result = await _archive.QueryAsync(from.UtcDateTime, to.UtcDateTime, maxPoints, thresholds, cancellationToken);
        return Ok(result);
    }
}
