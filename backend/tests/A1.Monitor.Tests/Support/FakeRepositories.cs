using A1.Monitor.Core.Data;
using A1.Monitor.Core.Models;

namespace A1.Monitor.Tests.Support;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// An in-memory sample repository that can be told to fail or to hang, to test database outages.
/// </summary>
//////////////////////////////////////////////////////////////////////////
internal sealed class FakeSampleRepository : ISampleRepository
{
    private readonly object _lock = new();
    private readonly List<Sample> _stored = new();

    /// <summary>When true, every call throws, like a database that is down.</summary>
    public bool Fail { get; set; }

    /// <summary>When true, every call waits until it is cancelled, like a database that does not answer.</summary>
    public bool Hang { get; set; }

    /// <summary>How many times AddAsync was called, also for failed calls.</summary>
    public int AddCalls { get; private set; }

    /// <summary>When set, GetRangeAsync returns this list instead of the stored samples.</summary>
    public IReadOnlyList<Sample>? RangeOverride { get; set; }

    /// <summary>The samples that were stored.</summary>
    public IReadOnlyList<Sample> Stored
    {
        get
        {
            lock (_lock)
            {
                return _stored.ToList();
            }
        }
    }

    /// <inheritdoc />
    public async Task AddAsync(Sample sample, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            AddCalls++;
        }

        await Gate(cancellationToken);
        lock (_lock)
        {
            sample.Id = _stored.Count + 1;
            _stored.Add(sample);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Sample>> GetRangeAsync(DateTime fromUtc, DateTime toUtc, int limit, CancellationToken cancellationToken = default)
    {
        await Gate(cancellationToken);
        if (RangeOverride is not null)
        {
            return RangeOverride;
        }

        lock (_lock)
        {
            return _stored
                .Where(s => s.TimestampUtc >= fromUtc && s.TimestampUtc <= toUtc)
                .OrderBy(s => s.TimestampUtc)
                .Take(limit)
                .ToList();
        }
    }

    private async Task Gate(CancellationToken cancellationToken)
    {
        if (Fail)
        {
            throw new InvalidOperationException("The database is down (test).");
        }

        if (Hang)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
    }
}

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// An in-memory alarm repository that gives new alarms an Id, like the database does.
/// </summary>
//////////////////////////////////////////////////////////////////////////
internal sealed class FakeAlarmRepository : IAlarmRepository
{
    private readonly object _lock = new();
    private readonly List<AlarmEvent> _rows = new();
    private long _nextId = 1;

    /// <summary>When true, every call throws, like a database that is down.</summary>
    public bool Fail { get; set; }

    /// <summary>How many times SaveAsync was called.</summary>
    public int SaveCalls { get; private set; }

    /// <summary>A copy of the rows as they are stored now.</summary>
    public IReadOnlyList<AlarmEvent> Rows
    {
        get
        {
            lock (_lock)
            {
                return _rows.Select(Copy).ToList();
            }
        }
    }

    /// <inheritdoc />
    public Task SaveAsync(AlarmEvent alarm, CancellationToken cancellationToken = default)
    {
        if (Fail)
        {
            throw new InvalidOperationException("The database is down (test).");
        }

        lock (_lock)
        {
            SaveCalls++;
            if (alarm.Id == 0)
            {
                alarm.Id = _nextId++;
                _rows.Add(Copy(alarm));
            }
            else
            {
                _rows.Single(r => r.Id == alarm.Id).EndUtc = alarm.EndUtc;
            }
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<AlarmEvent>> GetRangeAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            IReadOnlyList<AlarmEvent> result = _rows
                .Where(a => a.StartUtc >= fromUtc && a.StartUtc <= toUtc)
                .OrderByDescending(a => a.StartUtc)
                .Select(Copy)
                .ToList();
            return Task.FromResult(result);
        }
    }

    /// <inheritdoc />
    public Task<bool> AcknowledgeAsync(long id, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            var row = _rows.FirstOrDefault(r => r.Id == id);
            if (row is null)
            {
                return Task.FromResult(false);
            }

            row.Acknowledged = true;
            return Task.FromResult(true);
        }
    }

    private static AlarmEvent Copy(AlarmEvent a) => new()
    {
        Id = a.Id,
        StartUtc = a.StartUtc,
        EndUtc = a.EndUtc,
        Quantity = a.Quantity,
        Type = a.Type,
        Value = a.Value,
        Limit = a.Limit,
        Acknowledged = a.Acknowledged,
    };
}
