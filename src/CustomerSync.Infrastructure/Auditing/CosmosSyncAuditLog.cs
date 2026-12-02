using System.Net;
using CustomerSync.Core.Abstractions;
using CustomerSync.Core.Models;
using Microsoft.Azure.Cosmos;

namespace CustomerSync.Infrastructure.Auditing;

/// <summary>
/// Stores one document per sync run in Cosmos DB (NoSQL API), partitioned by run id.
/// Changes and discrepancies are embedded in the run document: one read tells the whole story of a run.
/// A document is capped at 2 MB, so a run with tens of thousands of changes would need the changes
/// split into separate documents in the same partition (the partition key already allows that).
/// </summary>
public sealed class CosmosSyncAuditLog : ISyncAuditLog
{
    private const string ListQuery =
        "SELECT c.runId, c.startedUtc, c.completedUtc, c.inserted, c.updated, c.unchanged, " +
        "c.changeCount, c.discrepancyCount FROM c WHERE c.docType = @docType " +
        "ORDER BY c.startedUtc DESC OFFSET 0 LIMIT @take";

    private readonly CosmosAuditContainerProvider _provider;

    public CosmosSyncAuditLog(CosmosAuditContainerProvider provider) => _provider = provider;

    public async Task RecordAsync(SyncAuditEntry entry, CancellationToken ct = default)
    {
        var container = await _provider.GetContainerAsync(ct);
        var document = AuditDocumentMapper.ToDocument(entry);

        // Upsert: a retry of the same run overwrites its own document instead of failing on a conflict.
        await container.UpsertItemAsync(document, new PartitionKey((double)document.RunId), cancellationToken: ct);
    }

    public async Task<SyncAuditEntry?> GetAsync(int runId, CancellationToken ct = default)
    {
        var container = await _provider.GetContainerAsync(ct);
        try
        {
            var response = await container.ReadItemAsync<RunAuditDocument>(
                AuditDocumentMapper.IdFor(runId), new PartitionKey((double)runId), cancellationToken: ct);
            return AuditDocumentMapper.ToEntry(response.Resource);
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<SyncAuditSummary>> ListRecentAsync(int take, CancellationToken ct = default)
    {
        var container = await _provider.GetContainerAsync(ct);
        var query = new QueryDefinition(ListQuery)
            .WithParameter("@docType", DocTypes.SyncRun)
            .WithParameter("@take", take);

        // No partition key: the query fans out across partitions. Fine for a small, TTL-bounded history;
        // a high-volume version would partition by month so the listing stays in one partition.
        var results = new List<SyncAuditSummary>();
        using var iterator = container.GetItemQueryIterator<RunSummaryRow>(query);
        while (iterator.HasMoreResults)
        {
            var page = await iterator.ReadNextAsync(ct);
            results.AddRange(page.Select(AuditDocumentMapper.ToSummary));
        }
        return results;
    }
}