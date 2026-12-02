using A1.Monitor.Api.Contracts;
using A1.Monitor.Core.Settings;
using A1.Monitor.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ILogger = Serilog.ILogger;

namespace A1.Monitor.Api.Controllers;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// A quick check that the backend is running and whether the database can be reached.
/// </summary>
/// <remarks>
/// Route: GET /api/health. A database that is down is reported, never an error,
/// because live monitoring continues without it (FR-DAT-05).
/// </remarks>
//////////////////////////////////////////////////////////////////////////
[ApiController]
[Route("api/health")]
public sealed class HealthController : ControllerBase
{
    private readonly IDbContextFactory<MonitorDbContext> _factory;
    private readonly ISettingsStore _store;
    private readonly IConfiguration _configuration;
    private readonly ILogger _logger;

    /// <summary>
    /// Creates the controller.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="factory">Makes database contexts.</param>
    /// <param name="store">The settings store, for the file path.</param>
    /// <param name="configuration">The host configuration, for the device type.</param>
    /// <param name="logger">The Serilog logger.</param>
    /// <Exceptions>None.</Exceptions>
    public HealthController(IDbContextFactory<MonitorDbContext> factory, ISettingsStore store, IConfiguration configuration, ILogger logger)
    {
        _factory = factory;
        _store = store;
        _configuration = configuration;
        _logger = logger.ForContext<HealthController>();
    }

    /// <summary>
    /// Reports that the backend is running, the database state and the device type.
    /// </summary>
    /// <returns>The health answer.</returns>
    /// <param name="cancellationToken">Cancels the database check when the client goes away.</param>
    /// <Exceptions>None.</Exceptions>
    [HttpGet]
    public async Task<ActionResult<HealthResponse>> Get(CancellationToken cancellationToken)
    {
        var databaseOk = false;
        try
        {
            await using var db = await _factory.CreateDbContextAsync(cancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            databaseOk = await db.Database.CanConnectAsync(timeout.Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.Warning(ex, "Health check: the database is not reachable.");
        }

        return Ok(new HealthResponse(
            "running",
            databaseOk ? "available" : "unavailable",
            _store.FilePath,
            _configuration["Device:Type"] ?? "SerialPort"));
    }
}
