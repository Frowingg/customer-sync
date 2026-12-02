using CustomerSync.Core.Models;
using CustomerSync.Infrastructure.Auditing;

namespace CustomerSync.Infrastructure.Tests;

/// <summary>
/// Checks the mapping to and from the Cosmos document without needing an emulator.
/// What these tests cannot cover is the real round trip to Cosmos (serialization, query, TTL).
/// </summary>
public class RunAuditDocumentTests
{
    private static SyncAuditEntry Sample() => new(
        RunId: 12,
        StartedUtc: new DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc),
        CompletedUtc: new DateTime(2026, 12, 2, 9, 0, 3, DateTimeKind.Utc),
        Inserted: 2,
        Updated: 1,
        Unchanged: 20,
        InsertedLegacyIds: new[] { 31, 32 },
        Changes: new[] { new CustomerChange(5, "City", "Roma", null) },
        Discrepancies: new[]
        {
            new AuditDiscrepancy(DiscrepancyType.OrphanedInTarget, 9, "Present in the target but no longer returned by the source. Not deleted.")
        });

    [Fact]
    public void ToDocument_UsesTheRunIdAsDocumentIdAndPrecomputesCounts()
    {
        var doc = AuditDocumentMapper.ToDocument(Sample());

        Assert.Equal("run-12", doc.Id);
        Assert.Equal(12, doc.RunId);
        Assert.Equal(DocTypes.SyncRun, doc.DocType);
        Assert.Equal(1, doc.ChangeCount);
        Assert.Equal(1, doc.DiscrepancyCount);
    }

    [Fact]
    public void RoundTrip_PreservesTheEntry()
    {
        var original = Sample();

        var restored = AuditDocumentMapper.ToEntry(AuditDocumentMapper.ToDocument(original));

        Assert.Equal(original.RunId, restored.RunId);
        Assert.Equal(original.StartedUtc, restored.StartedUtc);
        Assert.Equal(original.CompletedUtc, restored.CompletedUtc);
        Assert.Equal(original.InsertedLegacyIds, restored.InsertedLegacyIds);
        Assert.Equal(original.Changes, restored.Changes);
        Assert.Equal(original.Discrepancies, restored.Discrepancies);
    }

    [Fact]
    public void ToSummary_CopiesTheListingProjection()
    {
        var row = new RunSummaryRow { RunId = 4, Inserted = 1, Updated = 2, Unchanged = 3, ChangeCount = 5, DiscrepancyCount = 6 };

        var summary = AuditDocumentMapper.ToSummary(row);

        Assert.Equal(new SyncAuditSummary(4, row.StartedUtc, null, 1, 2, 3, 5, 6), summary);
    }
}