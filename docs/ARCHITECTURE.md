# Architecture

## Overview

```mermaid
flowchart LR
    L[Legacy.CustomerService<br/>CoreWCF / SOAP] -- GetCustomers --> A
    subgraph A[CustomerSync.Api]
        direction TB
        C[SyncController] --> S[SyncService<br/>CustomerSync.Core]
        S --> V[CustomerValidator]
        S --> D[CustomerComparer]
    end
    A -- EF Core --> DB[(SQL Server)]
    A -. audit log, optional .-> CD[(Cosmos DB)]
    U[Client] -- REST --> C
```

## Projects

| Project | Type | Responsibility |
|---|---|---|
| `Legacy.CustomerService` | ASP.NET Core + CoreWCF | Simulates the legacy system. SOAP contract `ICustomerService`. Seeded with deterministic data, including anomalies. |
| `CustomerSync.Core` | Class library | Domain model, validation, comparison, sync orchestration. No dependency on EF or WCF: depends only on interfaces. |
| `CustomerSync.Infrastructure` | Class library | EF Core `DbContext` and migrations, SQL Server store, SOAP client implementing `ICustomerSource`. Optional Cosmos DB audit log (`Auditing/`). |
| `CustomerSync.Api` | ASP.NET Core Web API | REST endpoints, DI wiring, OpenAPI, health check. |
| `CustomerSync.Functions` | Azure Functions (isolated worker) | Timer-triggered sync (`SyncSchedule` setting), same Core and Infrastructure registrations as the API. |
| `CustomerSync.Core.Tests` | xUnit | Unit tests for validation, comparison, `SyncService` and the audit builder (with fakes). |
| `CustomerSync.Infrastructure.Tests` | xUnit | SOAP client against the real legacy service, audit decorator and Cosmos document mapping (with fakes). |
| `CustomerSync.Api.Tests` | xUnit | Endpoint tests with `WebApplicationFactory`, in-memory SQLite and a fake source, including the audit endpoints. |

Dependencies point inward: `Api` → `Infrastructure` → `Core`.

### Why the SOAP contract is declared twice

CoreWCF (server) and `System.ServiceModel` (client) use different attribute types. The client in `Infrastructure` declares its own copy of the contract with the same XML namespace and operation names, exactly as a real consumer of a third-party SOAP service would. The WSDL is the shared agreement.

## Sync rules

The legacy system is the **source of truth** for customer data.

1. Fetch all customers from the legacy service.
2. Validate each record:
   - name is required;
   - email must be well-formed;
   - tax code must be present and 16 characters (person) or 11 digits (company VAT).
3. Detect duplicates in the source (same `LegacyId` appears twice).
4. Compare valid records with the target by `LegacyId`:
   - not in target: **insert**;
   - in target and different: **update** and record the changed fields;
   - identical: **unchanged**.
5. Customers present in the target but missing from the source are **flagged, never deleted**.
6. Everything is stored in a `SyncRun` with counters and a list of `Discrepancy` rows.
7. If the Cosmos DB audit log is enabled, the run is also written there as one document that includes, for every update, the old and new value of each changed field (SQL Server keeps only the counters).

### Discrepancy types

| Type | Meaning | Action taken |
|---|---|---|
| `InvalidRecord` | Source record failed validation | Skipped, reported with the reason |
| `DuplicateInSource` | Same `LegacyId` returned more than once | First kept, rest reported |
| `OrphanedInTarget` | In SQL Server but no longer in the source | Left untouched, reported |

Running the sync twice with unchanged source data must produce zero inserts and zero updates (idempotent).

## REST API

| Method | Path | Description |
|---|---|---|
| POST | `/api/sync/runs` | Run a sync now, return the run summary |
| GET | `/api/sync/runs` | List runs, newest first |
| GET | `/api/sync/runs/{id}` | Run summary with counters |
| GET | `/api/sync/runs/{id}/discrepancies` | Discrepancies of a run, filterable by type |
| GET | `/api/audit/runs` | Audit history from Cosmos DB, newest first (`?take=`, max 100). 404 if the audit log is not enabled |
| GET | `/api/audit/runs/{runId}` | One run with field-level changes, inserted customers and discrepancies |
| GET | `/health` | Liveness and database check |

## Decisions and trade-offs

- **Full fetch, not incremental.** Simple and correct for a demo-sized dataset. A `modifiedSince` operation on the legacy contract is the natural next step.
- **Flag, don't delete.** Deletions in an integration are risky; a person should decide.
- **Core has no framework dependencies,** so the business rules are tested without a database or a SOAP server.
- **Synchronous run via POST.** A background worker with a schedule would be the production choice; kept out of scope here.

### Audit log in Cosmos DB (optional)

Enabled by setting `ConnectionStrings:Cosmos`; without it nothing changes and `/api/audit/*` answers 404.

- **Why a second store.** SQL Server holds the current state of the customers and the run counters. The audit log answers a different question, "what exactly did this run change?", which SQL did not record (the changed fields were computed and then discarded). An append-only history of nested, self-contained documents that expires on its own is a good fit for a document database; the relational model buys nothing here.
- **One document per run.** Counters, inserted ids, field-level changes and discrepancies are embedded, so one read returns the whole story of a run. Discrepancies also exist in SQL; the copy is deliberate, so the audit entry does not depend on joining anything.
- **Partition key `/runId`.** High cardinality, and the main access path (a run by id) is a point read at about 1 RU. The cost: listing recent runs is a cross-partition query. That is fine for a small, TTL-bounded history; at high volume the key would become a time bucket (for example the month) so listings stay in one partition. A single document is limited to 2 MB; a run with a huge number of changes would need them split into separate documents in the same partition.
- **TTL.** The container expires entries after `Cosmos:RetentionDays` (default 90), so the history does not grow without bound and old values do not live forever.
- **No change to the sync flow.** `AuditingCustomerStore` decorates `ICustomerStore`. It keeps a copy of the customers when they are loaded and compares it with the tracked entities when the run is saved. This relies on `GetAllAsync` being called before `SaveAsync` in the same scope (which `SyncService` does), hence a scoped instance. A 3-line hook inside `SyncService` would be more explicit; it was avoided to leave the tested sync code untouched.
- **Two stores, no shared transaction.** SQL is the source of truth and is saved first. If SQL fails, the error propagates and nothing is audited. If only the audit write fails, the sync has already succeeded, so the failure is logged and the run is simply missing from the history. The opposite order, or failing the sync because of the audit, would be worse. Delivery guarantees would need an outbox, which is out of scope.
- **Lazy connection.** The Cosmos client, database and container are created on the first audit call, not at startup, so a wrong connection string or a still-starting emulator cannot stop the app or a sync. The next run retries.
- **Personal data.** The audit entry stores old and new values, including emails and tax codes. In a real system this needs a decision (store field names only, or hashes), access control on `/api/audit`, and the TTL above. The demo data is invented.
- **Local emulator.** The vNext emulator runs in gateway mode only and the .NET SDK needs it over HTTPS (`--protocol https`) with its self-signed certificate. `Cosmos:UseEmulator=true` switches the client to gateway mode and accepts that certificate; never use it against a real account. The account key in `docker-compose.yml` is the emulator's published well-known key, not a secret. Against Azure, prefer Microsoft Entra ID (managed identity) to a key.
