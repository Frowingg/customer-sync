using System;
using System.Collections.Generic;
using System.Linq;

using CustomerSync.Core.Models;

namespace CustomerSync.Infrastructure.Auditing;

// Cosmos-side shape of an audit entry. Kept separate from the Core records so that storage concerns
// (the "id" property, the document type, precomputed counts) do not leak into the domain.
// Property names are serialized in camelCase (see CosmosAuditContainerProvider), so Id becomes "id".

public class RunAuditDocument
{
    public string Id { get; set; } = "";
    public int RunId { get; set; }
    public string DocType { get; set; } = DocTypes.SyncRun;
    public DateTime StartedUtc { get; set; }
    public DateTime? CompletedUtc { get; set; }
    public int Inserted { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    public int ChangeCount { get; set; }
    public int DiscrepancyCount { get; set; }
    public List<int> InsertedLegacyIds { get; set; } = new();
    public List<ChangeDocument> Changes { get; set; } = new();
    public List<DiscrepancyDocument> Discrepancies { get; set; } = new();
}

public class ChangeDocument
{
    public int LegacyId { get; set; }
    public string Field { get; set; } = "";
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
}

public class DiscrepancyDocument
{
    public string Type { get; set; } = "";
    public int LegacyId { get; set; }
    public string Detail { get; set; } = "";
}

/// <summary>Projection used by the listing query: no heavy arrays.</summary>
public class RunSummaryRow
{
    public int RunId { get; set; }
    public DateTime StartedUtc { get; set; }
    public DateTime? CompletedUtc { get; set; }
    public int Inserted { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    public int ChangeCount { get; set; }
    public int DiscrepancyCount { get; set; }
}

public static class DocTypes
{
    public const string SyncRun = "syncRun";
}

public static class AuditDocumentMapper
{
    public static string IdFor(int runId) => $"run-{runId}";

    public static RunAuditDocument ToDocument(SyncAuditEntry entry) => new()
    {
        Id = IdFor(entry.RunId),
        RunId = entry.RunId,
        StartedUtc = entry.StartedUtc,
        CompletedUtc = entry.CompletedUtc,
        Inserted = entry.Inserted,
        Updated = entry.Updated,
        Unchanged = entry.Unchanged,
        ChangeCount = entry.Changes.Count,
        DiscrepancyCount = entry.Discrepancies.Count,
        InsertedLegacyIds = entry.InsertedLegacyIds.ToList(),
        Changes = entry.Changes
            .Select(c => new ChangeDocument { LegacyId = c.LegacyId, Field = c.Field, OldValue = c.OldValue, NewValue = c.NewValue })
            .ToList(),
        Discrepancies = entry.Discrepancies
            .Select(d => new DiscrepancyDocument { Type = d.Type.ToString(), LegacyId = d.LegacyId, Detail = d.Detail })
            .ToList()
    };

    public static SyncAuditEntry ToEntry(RunAuditDocument doc) => new(
        doc.RunId,
        doc.StartedUtc,
        doc.CompletedUtc,
        doc.Inserted,
        doc.Updated,
        doc.Unchanged,
        doc.InsertedLegacyIds,
        doc.Changes.Select(c => new CustomerChange(c.LegacyId, c.Field, c.OldValue, c.NewValue)).ToList(),
        doc.Discrepancies.Select(d => new AuditDiscrepancy(Enum.Parse<DiscrepancyType>(d.Type), d.LegacyId, d.Detail)).ToList());

    public static SyncAuditSummary ToSummary(RunSummaryRow row) => new(
        row.RunId, row.StartedUtc, row.CompletedUtc, row.Inserted, row.Updated, row.Unchanged,
        row.ChangeCount, row.DiscrepancyCount);
}