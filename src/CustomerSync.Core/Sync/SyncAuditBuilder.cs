using CustomerSync.Core.Models;

namespace CustomerSync.Core.Sync;

/// <summary>
/// Builds a <see cref="SyncAuditEntry"/> from the state of the target before and after a run.
/// Pure logic, no I/O: the decorator in Infrastructure only feeds it.
/// </summary>
public static class SyncAuditBuilder
{
    /// <summary>Copies the customers so later in-place updates do not alter the "before" picture.</summary>
    public static IReadOnlyDictionary<int, Customer> Snapshot(IEnumerable<Customer> customers)
    {
        var snapshot = new Dictionary<int, Customer>();
        foreach (var customer in customers)
        {
            snapshot[customer.LegacyId] = new Customer
            {
                Id = customer.Id,
                LegacyId = customer.LegacyId,
                Name = customer.Name,
                Email = customer.Email,
                TaxCode = customer.TaxCode,
                City = customer.City,
                UpdatedUtc = customer.UpdatedUtc
            };
        }
        return snapshot;
    }

    /// <param name="run">The run, already saved (so <see cref="SyncRun.Id"/> is set).</param>
    /// <param name="before">Snapshot taken when the existing customers were loaded.</param>
    /// <param name="existingNow">The same customers after the sync updated them in place.</param>
    /// <param name="inserted">Customers created by this run.</param>
    public static SyncAuditEntry Build(
        SyncRun run,
        IReadOnlyDictionary<int, Customer> before,
        IEnumerable<Customer> existingNow,
        IEnumerable<Customer> inserted)
    {
        var changes = new List<CustomerChange>();
        foreach (var now in existingNow)
        {
            if (!before.TryGetValue(now.LegacyId, out var old)) continue;

            // Reuse the comparer the sync itself uses, so "what counts as a change" has one definition.
            var current = new SourceCustomer(now.LegacyId, now.Name, now.Email, now.TaxCode, now.City);
            foreach (var field in CustomerComparer.ChangedFields(old, current))
                changes.Add(new CustomerChange(now.LegacyId, field, ValueOf(old, field), ValueOf(now, field)));
        }

        return new SyncAuditEntry(
            run.Id,
            run.StartedUtc,
            run.CompletedUtc,
            run.Inserted,
            run.Updated,
            run.Unchanged,
            inserted.Select(c => c.LegacyId).ToList(),
            changes,
            run.Discrepancies.Select(d => new AuditDiscrepancy(d.Type, d.LegacyId, d.Detail)).ToList());
    }

    private static string? ValueOf(Customer customer, string field) => field switch
    {
        nameof(Customer.Name) => customer.Name,
        nameof(Customer.Email) => customer.Email,
        nameof(Customer.TaxCode) => customer.TaxCode,
        nameof(Customer.City) => customer.City,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Field is not tracked by the audit log.")
    };
}