using CustomerSync.Core.Abstractions;
using CustomerSync.Core.Models;
using CustomerSync.Core.Sync;
using Microsoft.Extensions.Logging;

namespace CustomerSync.Infrastructure.Auditing;

/// <summary>
/// Decorates the real store so every run also leaves an audit entry, without touching
/// <see cref="SyncService"/> or the SQL store.
///
/// How it sees field-level changes: when the existing customers are loaded it keeps a copy;
/// the sync then updates the tracked entities in place; on save it compares copy and entities.
/// This relies on GetAllAsync being called before SaveAsync in the same scope, which is exactly
/// what SyncService does. The instance is therefore scoped, one per run.
///
/// Failure policy: SQL Server is the source of truth. If the SQL save fails, the exception
/// propagates and nothing is audited. If only the audit write fails, the sync has already
/// succeeded, so the failure is logged and swallowed. The two stores cannot be committed together.
/// </summary>
public sealed class AuditingCustomerStore : ICustomerStore
{
    private readonly ICustomerStore _inner;
    private readonly ISyncAuditLog _audit;
    private readonly ILogger<AuditingCustomerStore> _logger;

    private IReadOnlyList<Customer> _loaded = Array.Empty<Customer>();
    private IReadOnlyDictionary<int, Customer> _before = new Dictionary<int, Customer>();

    public AuditingCustomerStore(ICustomerStore inner, ISyncAuditLog audit, ILogger<AuditingCustomerStore> logger)
    {
        _inner = inner;
        _audit = audit;
        _logger = logger;
    }

    public async Task<IReadOnlyList<Customer>> GetAllAsync(CancellationToken ct = default)
    {
        var customers = await _inner.GetAllAsync(ct);
        _loaded = customers;
        _before = SyncAuditBuilder.Snapshot(customers);
        return customers;
    }

    public async Task SaveAsync(SyncRun run, IReadOnlyList<Customer> newCustomers, CancellationToken ct = default)
    {
        await _inner.SaveAsync(run, newCustomers, ct);

        try
        {
            var entry = SyncAuditBuilder.Build(run, _before, _loaded, newCustomers);
            await _audit.RecordAsync(entry, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Sync run {RunId} was saved but its audit entry could not be written.", run.Id);
        }
    }
}