using A1.Monitor.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace A1.Monitor.Tests.Support;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Makes an empty in-memory database for repository tests.
/// </summary>
/// <remarks>
/// The in-memory provider checks the model, the value converters and the
/// queries' logic, but it is not SQL Server, so SQL-specific behaviour is
/// only proved by the real migration run.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
internal sealed class TestDb : IDbContextFactory<MonitorDbContext>
{
    private readonly DbContextOptions<MonitorDbContext> _options;

    /// <summary>
    /// Creates a new empty database with a unique name.
    /// </summary>
    /// <returns>Nothing.</returns>
    public TestDb()
    {
        _options = new DbContextOptionsBuilder<MonitorDbContext>()
            .UseInMemoryDatabase("test-" + Guid.NewGuid().ToString("N"))
            .Options;
    }

    /// <summary>
    /// Makes a new context on the same database.
    /// </summary>
    /// <returns>A new context; the caller disposes it.</returns>
    public MonitorDbContext CreateDbContext() => new(_options);
}
