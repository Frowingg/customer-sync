namespace CustomerSync.Core.Models;

/// <summary>One field of one existing customer that the sync overwrote.</summary>
public record CustomerChange(int LegacyId, string Field, string? OldValue, string? NewValue);

/// <summary>A discrepancy as reported during a run (copied, so the audit entry stands on its own).</summary>
public record AuditDiscrepancy(DiscrepancyType Type, int LegacyId, string Detail);

/// <summary>Everything one sync run did, in a single self-contained object.</summary>
public record SyncAuditEntry(
    int RunId,
    DateTime StartedUtc,
    DateTime? CompletedUtc,
    int Inserted,
    int Updated,
    int Unchanged,
    IReadOnlyList<int> InsertedLegacyIds,
    IReadOnlyList<CustomerChange> Changes,
    IReadOnlyList<AuditDiscrepancy> Discrepancies);

/// <summary>Light version of <see cref="SyncAuditEntry"/> for listings.</summary>
public record SyncAuditSummary(
    int RunId,
    DateTime StartedUtc,
    DateTime? CompletedUtc,
    int Inserted,
    int Updated,
    int Unchanged,
    int ChangeCount,
    int DiscrepancyCount);