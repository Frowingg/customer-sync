using CustomerSync.Core.Models;

namespace CustomerSync.Core.Abstractions;

/// <summary>
/// Append-only, self-contained record of what each sync run did (field-level changes included).
/// It complements the relational store: SQL Server holds the current state, this holds the history.
/// </summary>
public interface ISyncAuditLog
{
    Task RecordAsync(SyncAuditEntry entry, CancellationToken ct = default);

    Task<SyncAuditEntry?> GetAsync(int runId, CancellationToken ct = default);

    /// <summary>Most recent runs first.</summary>
    Task<IReadOnlyList<SyncAuditSummary>> ListRecentAsync(int take, CancellationToken ct = default);
}