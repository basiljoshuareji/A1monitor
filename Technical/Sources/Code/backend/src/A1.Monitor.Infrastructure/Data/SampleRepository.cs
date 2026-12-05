using A1.Monitor.Core.Data;
using A1.Monitor.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace A1.Monitor.Infrastructure.Data;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Stores and reads samples with Entity Framework Core.
/// </summary>
/// <remarks>
/// Each call uses its own short-lived context from the factory, so the class
/// can live as a singleton next to the acquisition loop. Reads are not
/// tracked because the results only go to the screen.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class SampleRepository : ISampleRepository
{
    /// <summary>
    /// The range query for SQL Server: the oldest rows of the range, read in time order through the time index
    /// (a constant, so the index name is no SQL injection risk). {0} is the row limit, {1} the start and {2} the end.
    /// </summary>
    private const string SqlServerRangeQuery =
        "SELECT TOP({0}) * FROM [Samples] WITH (INDEX([" + MonitorDbContext.SamplesTimestampIndex + "])) "
        + "WHERE [TimestampUtc] >= {1} AND [TimestampUtc] <= {2} ORDER BY [TimestampUtc]";

    private readonly IDbContextFactory<MonitorDbContext> _factory;

    /// <summary>
    /// Creates the repository.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="factory">The factory that makes database contexts.</param>
    /// <Exceptions>
    /// ArgumentNullException when the factory is null.
    /// </Exceptions>
    public SampleRepository(IDbContextFactory<MonitorDbContext> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factory = factory;
    }

    /// <inheritdoc />
    public async Task AddAsync(Sample sample, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sample);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        db.Samples.Add(sample);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Reads the samples in a time range, oldest first.
    /// </summary>
    /// <returns>Samples sorted by time, oldest first; at most limit items (the oldest ones when the range holds more).</returns>
    /// <param name="fromUtc">Start of the range, in UTC, included.</param>
    /// <param name="toUtc">End of the range, in UTC, included.</param>
    /// <param name="limit">The most rows to return.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <Exceptions>
    /// ArgumentOutOfRangeException when limit is below 1. Any database exception when the database is not reachable.
    /// </Exceptions>
    /// <remarks>
    /// On SQL Server the rows are read through the time index, which hands them over in time order, so the
    /// query needs no sort. The plain "WHERE and ORDER BY" query let SQL Server choose a table scan followed by
    /// a sort, and a sort needs a memory grant. On this PC SQL Server is short of memory, and the query then
    /// waited for its grant until the 30 s command timeout ended it (the Query Store showed 30 s of "Memory"
    /// waits and no CPU time), so a range of about 8 hours or more (the 12 hour refill of the live graphs)
    /// came back as "The database is not available". The index plan needs no grant. Other providers (the
    /// in-memory database of the tests) take the plain query, which gives the same rows.
    /// </remarks>
    public async Task<IReadOnlyList<Sample>> GetRangeAsync(DateTime fromUtc, DateTime toUtc, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        if (!db.Database.IsSqlServer())
        {
            return await db.Samples
                .AsNoTracking()
                .Where(s => s.TimestampUtc >= fromUtc && s.TimestampUtc <= toUtc)
                .OrderBy(s => s.TimestampUtc)
                .Take(limit)
                .ToListAsync(cancellationToken);
        }

        var rows = await db.Samples
            .FromSqlRaw(SqlServerRangeQuery, limit, fromUtc, toUtc)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        // EF Core puts its own SELECT around raw SQL, and that outer SELECT does not promise an order. The rows
        // come in time order already, so this is one quick pass that only sorts when something is out of order.
        for (var i = 1; i < rows.Count; i++)
        {
            if (rows[i].TimestampUtc < rows[i - 1].TimestampUtc)
            {
                rows.Sort((a, b) => a.TimestampUtc.CompareTo(b.TimestampUtc));
                break;
            }
        }

        return rows;
    }
}
