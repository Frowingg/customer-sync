using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CustomerSync.Core.Abstractions;
using CustomerSync.Core.Models;
using CustomerSync.Infrastructure.Auditing;
using CustomerSync.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CustomerSync.Api.Tests;

public class InMemoryAuditLog : ISyncAuditLog
{
    private readonly Dictionary<int, SyncAuditEntry> _entries = new();

    public Task RecordAsync(SyncAuditEntry entry, CancellationToken ct = default)
    {
        _entries[entry.RunId] = entry;
        return Task.CompletedTask;
    }

    public Task<SyncAuditEntry?> GetAsync(int runId, CancellationToken ct = default) =>
        Task.FromResult(_entries.GetValueOrDefault(runId));

    public Task<IReadOnlyList<SyncAuditSummary>> ListRecentAsync(int take, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<SyncAuditSummary>>(_entries.Values
            .OrderByDescending(e => e.StartedUtc)
            .Take(take)
            .Select(e => new SyncAuditSummary(
                e.RunId, e.StartedUtc, e.CompletedUtc, e.Inserted, e.Updated, e.Unchanged,
                e.Changes.Count, e.Discrepancies.Count))
            .ToList());
}

/// <summary>
/// The real API with the audit decorator wired around the real SQL store (SQLite in memory),
/// and an in-memory audit log standing in for Cosmos DB.
/// </summary>
public class AuditEnabledApiFactory : ApiFactory
{
    public InMemoryAuditLog Audit { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ISyncAuditLog>(Audit);
            services.RemoveAll<ICustomerStore>();
            services.AddScoped<ICustomerStore>(sp => new AuditingCustomerStore(
                ActivatorUtilities.CreateInstance<SqlCustomerStore>(sp),
                sp.GetRequiredService<ISyncAuditLog>(),
                NullLogger<AuditingCustomerStore>.Instance));
        });
    }
}

public class AuditApiTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static SourceCustomer Valid(int id) =>
        new(id, $"Customer {id}", $"c{id}@example.test", $"DEMO{id:D4}A01H501Z", "Roma");

    [Fact]
    public async Task WhenAuditIsNotConfigured_EndpointsExplainItAndSyncStillWorks()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        factory.Source.Items.Add(Valid(1));

        var sync = await client.PostAsync("/api/sync/runs", null);
        var audit = await client.GetAsync("/api/audit/runs");

        Assert.Equal(HttpStatusCode.Created, sync.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, audit.StatusCode);
    }

    [Fact]
    public async Task AfterAnUpdate_TheAuditEntryHasTheFieldLevelChange()
    {
        using var factory = new AuditEnabledApiFactory();
        using var client = factory.CreateClient();

        factory.Source.Items.Add(Valid(1));
        await client.PostAsync("/api/sync/runs", null);

        factory.Source.Items[0] = Valid(1) with { Name = "Renamed" };
        await client.PostAsync("/api/sync/runs", null);

        var first = await client.GetFromJsonAsync<SyncAuditEntry>("/api/audit/runs/1", Json);
        var second = await client.GetFromJsonAsync<SyncAuditEntry>("/api/audit/runs/2", Json);

        Assert.NotNull(first);
        Assert.Equal(new[] { 1 }, first.InsertedLegacyIds);
        Assert.NotNull(second);
        var change = Assert.Single(second.Changes);
        Assert.Equal(new CustomerChange(1, "Name", "Customer 1", "Renamed"), change);
    }

    [Fact]
    public async Task ListRuns_ReturnsSummariesAndUnknownRunIsNotFound()
    {
        using var factory = new AuditEnabledApiFactory();
        using var client = factory.CreateClient();
        factory.Source.Items.Add(Valid(1));
        await client.PostAsync("/api/sync/runs", null);

        var list = await client.GetFromJsonAsync<List<SyncAuditSummary>>("/api/audit/runs", Json);
        var missing = await client.GetAsync("/api/audit/runs/999");

        Assert.NotNull(list);
        Assert.Single(list);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }
}