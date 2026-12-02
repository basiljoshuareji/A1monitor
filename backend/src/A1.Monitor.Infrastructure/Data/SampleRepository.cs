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

    /// <inheritdoc />
    public async Task<IReadOnlyList<Sample>> GetRangeAsync(DateTime fromUtc, DateTime toUtc, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.Samples
            .AsNoTracking()
            .Where(s => s.TimestampUtc >= fromUtc && s.TimestampUtc <= toUtc)
            .OrderBy(s => s.TimestampUtc)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }
}
