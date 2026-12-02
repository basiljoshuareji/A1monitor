using A1.Monitor.Core.Models;

namespace A1.Monitor.Core.Data;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// Stores and reads samples (FR-DAT-01, FR-DAT-03).
/// </summary>
/// <remarks>
/// Behind an interface so the services can be tested without SQL Server.
/// Any call can fail when the database is down; the acquisition loop catches
/// that and carries on (FR-DAT-05).
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public interface ISampleRepository
{
    /// <summary>
    /// Saves one sample.
    /// </summary>
    /// <returns>A task that finishes when the sample is stored; the sample's Id is then set.</returns>
    /// <param name="sample">The sample to store.</param>
    /// <param name="cancellationToken">Cancels the save, used for the short database timeout.</param>
    /// <Exceptions>
    /// Any database exception when the database is not reachable.
    /// </Exceptions>
    Task AddAsync(Sample sample, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the samples in a time range.
    /// </summary>
    /// <returns>Samples sorted by time, oldest first; at most limit items.</returns>
    /// <param name="fromUtc">Start of the range, in UTC, included.</param>
    /// <param name="toUtc">End of the range, in UTC, included.</param>
    /// <param name="limit">The most rows to return.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <Exceptions>
    /// Any database exception when the database is not reachable.
    /// </Exceptions>
    Task<IReadOnlyList<Sample>> GetRangeAsync(DateTime fromUtc, DateTime toUtc, int limit, CancellationToken cancellationToken = default);
}
