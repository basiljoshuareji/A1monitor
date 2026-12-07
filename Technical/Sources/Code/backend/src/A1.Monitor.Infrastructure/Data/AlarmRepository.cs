using A1.Monitor.Core.Data;
using A1.Monitor.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace A1.Monitor.Infrastructure.Data;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Stores and reads alarm events with Entity Framework Core.
/// </summary>
/// <remarks>
/// When an alarm that is already stored is saved again, only its end time is
/// written. This keeps an acknowledgement that the user made while the alarm
/// was still active, because the alarm engine's own copy does not know about it.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public sealed class AlarmRepository : IAlarmRepository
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
    public AlarmRepository(IDbContextFactory<MonitorDbContext> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factory = factory;
    }

    /// <inheritdoc />
    public async Task SaveAsync(AlarmEvent alarm, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(alarm);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        if (alarm.Id == 0)
        {
            db.Alarms.Add(alarm);
        }
        else
        {
            db.Alarms.Attach(alarm);
            db.Entry(alarm).Property(a => a.EndUtc).IsModified = true;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AlarmEvent>> GetRangeAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.Alarms
            .AsNoTracking()
            .Where(a => a.StartUtc >= fromUtc && a.StartUtc <= toUtc)
            .OrderByDescending(a => a.StartUtc)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<int> CloseOpenAsync(CancellationToken cancellationToken = default)
    {
        // Program.cs calls CloseOpenAsync at startup.
        // It finds alarms left open by a previous run, for example after a crash or a forced stop, and
        // ends them at the time of the last saved sample, or at their own start time if no later sample exists.
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var open = await db.Alarms.Where(a => a.EndUtc == null).ToListAsync(cancellationToken);
        if (open.Count == 0)
        {
            return 0;
        }

        var lastSample = await db.Samples.MaxAsync(s => (DateTime?)s.TimestampUtc, cancellationToken);
        foreach (var alarm in open)
        {
            alarm.EndUtc = lastSample is not null && lastSample > alarm.StartUtc ? lastSample : alarm.StartUtc;
        }

        await db.SaveChangesAsync(cancellationToken);
        return open.Count;
    }

    /// <inheritdoc />
    public async Task<bool> AcknowledgeAsync(long id, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var alarm = await db.Alarms.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (alarm is null)
        {
            return false;
        }

        alarm.Acknowledged = true;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
