using CustomerSync.Core.Abstractions;
using CustomerSync.Core.Models;
using CustomerSync.Core.Sync;
using CustomerSync.Infrastructure.Auditing;
using Microsoft.Extensions.Logging.Abstractions;

namespace CustomerSync.Infrastructure.Tests;

public class AuditingCustomerStoreTests
{
    private sealed class StubSource : ICustomerSource
    {
        public List<SourceCustomer> Items { get; } = new();

        public Task<IReadOnlyList<SourceCustomer>> GetCustomersAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SourceCustomer>>(Items.ToList());
    }

    private sealed class InMemoryStore : ICustomerStore
    {
        private int _nextRunId = 1;

        public List<Customer> Customers { get; } = new();
        public bool FailOnSave { get; set; }

        public Task<IReadOnlyList<Customer>> GetAllAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Customer>>(Customers.ToList());

        public Task SaveAsync(SyncRun run, IReadOnlyList<Customer> newCustomers, CancellationToken ct = default)
        {
            if (FailOnSave) throw new InvalidOperationException("SQL is down.");
            run.Id = _nextRunId++; // what EF does on SaveChanges
            Customers.AddRange(newCustomers);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingAuditLog : ISyncAuditLog
    {
        public List<SyncAuditEntry> Entries { get; } = new();

        public Task RecordAsync(SyncAuditEntry entry, CancellationToken ct = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }

        public Task<SyncAuditEntry?> GetAsync(int runId, CancellationToken ct = default) =>
            Task.FromResult(Entries.FirstOrDefault(e => e.RunId == runId));

        public Task<IReadOnlyList<SyncAuditSummary>> ListRecentAsync(int take, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SyncAuditSummary>>(Array.Empty<SyncAuditSummary>());
    }

    private sealed class BrokenAuditLog : ISyncAuditLog
    {
        public Task RecordAsync(SyncAuditEntry entry, CancellationToken ct = default) =>
            throw new InvalidOperationException("Cosmos is down.");

        public Task<SyncAuditEntry?> GetAsync(int runId, CancellationToken ct = default) =>
            throw new InvalidOperationException("Cosmos is down.");

        public Task<IReadOnlyList<SyncAuditSummary>> ListRecentAsync(int take, CancellationToken ct = default) =>
            throw new InvalidOperationException("Cosmos is down.");
    }

    private static SourceCustomer Valid(int id, string? name = null) =>
        new(id, name ?? $"Customer {id}", $"c{id}@example.test", $"DEMO{id:D4}A01H501Z", "Roma");

    private static (SyncService Service, StubSource Source, InMemoryStore Store) Create(ISyncAuditLog audit)
    {
        var source = new StubSource();
        var store = new InMemoryStore();
        var decorated = new AuditingCustomerStore(store, audit, NullLogger<AuditingCustomerStore>.Instance);
        return (new SyncService(source, decorated), source, store);
    }

    [Fact]
    public async Task FirstRun_RecordsInsertedCustomersWithTheRunIdAssignedByTheStore()
    {
        var audit = new RecordingAuditLog();
        var (service, source, _) = Create(audit);
        source.Items.AddRange(new[] { Valid(1), Valid(2) });

        await service.RunAsync();

        var entry = Assert.Single(audit.Entries);
        Assert.Equal(1, entry.RunId);
        Assert.Equal(new[] { 1, 2 }, entry.InsertedLegacyIds);
        Assert.Empty(entry.Changes);
    }

    [Fact]
    public async Task SecondRun_RecordsTheFieldLevelChangeThatSyncServiceAppliedInPlace()
    {
        var audit = new RecordingAuditLog();
        var (service, source, _) = Create(audit);
        source.Items.Add(Valid(1));
        await service.RunAsync();

        source.Items[0] = Valid(1, name: "Renamed");
        await service.RunAsync();

        var second = audit.Entries[1];
        var change = Assert.Single(second.Changes);
        Assert.Equal(new CustomerChange(1, "Name", "Customer 1", "Renamed"), change);
        Assert.Equal(1, second.Updated);
    }

    [Fact]
    public async Task IfTheAuditWriteFails_TheSyncStillSucceeds()
    {
        var (service, source, store) = Create(new BrokenAuditLog());
        source.Items.Add(Valid(1));

        var run = await service.RunAsync();

        Assert.Equal(1, run.Inserted);
        Assert.Single(store.Customers);
    }

    [Fact]
    public async Task IfTheSqlSaveFails_TheErrorPropagatesAndNothingIsAudited()
    {
        var audit = new RecordingAuditLog();
        var (service, source, store) = Create(audit);
        store.FailOnSave = true;
        source.Items.Add(Valid(1));

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.RunAsync());

        Assert.Empty(audit.Entries);
    }
}