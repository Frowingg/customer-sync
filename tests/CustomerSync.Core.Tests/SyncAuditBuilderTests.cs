using CustomerSync.Core.Models;
using CustomerSync.Core.Sync;

namespace CustomerSync.Core.Tests;

public class SyncAuditBuilderTests
{
    private static Customer Existing(int legacyId) => new()
    {
        Id = legacyId,
        LegacyId = legacyId,
        Name = $"Customer {legacyId}",
        Email = $"c{legacyId}@example.test",
        TaxCode = $"DEMO{legacyId:D4}A01H501Z",
        City = "Roma",
        UpdatedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
    };

    [Fact]
    public void Build_ReportsOldAndNewValueOfEveryChangedField()
    {
        var customer = Existing(1);
        var before = SyncAuditBuilder.Snapshot(new[] { customer });

        customer.Name = "Renamed";
        customer.Email = "new@example.test";
        customer.TaxCode = "DEMO9999A01H501Z";
        customer.City = null;

        var entry = SyncAuditBuilder.Build(new SyncRun { Id = 7 }, before, new[] { customer }, Array.Empty<Customer>());

        Assert.Equal(7, entry.RunId);
        Assert.Equal(4, entry.Changes.Count);
        Assert.Contains(new CustomerChange(1, "Name", "Customer 1", "Renamed"), entry.Changes);
        Assert.Contains(new CustomerChange(1, "Email", "c1@example.test", "new@example.test"), entry.Changes);
        Assert.Contains(new CustomerChange(1, "TaxCode", "DEMO0001A01H501Z", "DEMO9999A01H501Z"), entry.Changes);
        Assert.Contains(new CustomerChange(1, "City", "Roma", null), entry.Changes);
    }

    [Fact]
    public void Build_WithoutChanges_ReportsNone()
    {
        var customer = Existing(1);
        var before = SyncAuditBuilder.Snapshot(new[] { customer });

        var entry = SyncAuditBuilder.Build(new SyncRun(), before, new[] { customer }, Array.Empty<Customer>());

        Assert.Empty(entry.Changes);
    }

    [Fact]
    public void Snapshot_IsACopy_SoLaterEditsDoNotLeakIntoIt()
    {
        var customer = Existing(1);

        var before = SyncAuditBuilder.Snapshot(new[] { customer });
        customer.Name = "Changed afterwards";

        Assert.Equal("Customer 1", before[1].Name);
    }

    [Fact]
    public void Build_CopiesCountersInsertedIdsAndDiscrepancies()
    {
        var run = new SyncRun { Id = 3, Inserted = 2, Updated = 0, Unchanged = 5 };
        run.Discrepancies.Add(new Discrepancy { Type = DiscrepancyType.InvalidRecord, LegacyId = 9, Detail = "Name is required." });
        var inserted = new[] { Existing(10), Existing(11) };

        var entry = SyncAuditBuilder.Build(
            run, SyncAuditBuilder.Snapshot(Array.Empty<Customer>()), Array.Empty<Customer>(), inserted);

        Assert.Equal(2, entry.Inserted);
        Assert.Equal(5, entry.Unchanged);
        Assert.Equal(new[] { 10, 11 }, entry.InsertedLegacyIds);
        var discrepancy = Assert.Single(entry.Discrepancies);
        Assert.Equal(new AuditDiscrepancy(DiscrepancyType.InvalidRecord, 9, "Name is required."), discrepancy);
    }
}