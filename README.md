# CustomerSync
![CI](https://github.com/Frowingg/customer-sync/actions/workflows/ci.yml/badge.svg)

An integration service that pulls customer records from a **legacy SOAP/WCF service**, validates them, synchronizes them into **SQL Server**, and reports every data discrepancy through a REST API.

The domain and all data are invented. The project exists to demonstrate a typical enterprise integration scenario: a legacy system you cannot change, a modern .NET service that consumes it, and reliable reporting on data quality.

> **Status:** complete as a demo. Possible next steps are listed in [docs/ROADMAP.md](docs/ROADMAP.md).

## What it does

- **Legacy side** (`Legacy.CustomerService`): a SOAP service built with [CoreWCF](https://github.com/CoreWCF/CoreWCF) on .NET 10, exposing customer data with a few deliberate anomalies (invalid emails, duplicates, missing fields).
- **Modern side** (`CustomerSync.Api`): an ASP.NET Core Web API that reads the legacy service, validates each record, inserts or updates customers in SQL Server (Entity Framework Core), and flags problems instead of silently dropping them.
- **Scheduled sync** (`CustomerSync.Functions`): an Azure Function with a timer trigger runs the same sync on a schedule, reusing Core and Infrastructure unchanged.
- **Reporting:** every sync run is stored with counters (inserted, updated, unchanged) and a list of discrepancies, available over REST.
- **Audit log (optional):** when Cosmos DB is configured, each run is also saved as a document with the old and new value of every field it changed. See [Audit log](#audit-log-optional).

## Architecture

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the diagram, sync rules and design decisions.

## Run it

Requirements: Docker Desktop (or Docker Engine + Compose).

```bash
cp .env.example .env      # set a strong SQL Server password
docker compose up --build
```

- Sync API: http://localhost:5000/api/sync/runs (health check: http://localhost:5000/health)
- Legacy SOAP service endpoint: http://localhost:5001/CustomerService.svc

Trigger a sync:

```bash
curl -X POST http://localhost:5000/api/sync/runs
```

First run against the seeded legacy data (30 records, 5 of them deliberately dirty):

```json
{ "id": 1, "inserted": 26, "updated": 0, "unchanged": 0, "discrepancyCount": 5 }
```

`GET /api/sync/runs/1/discrepancies`:

```json
[
  { "type": "InvalidRecord",     "legacyId": 7,  "detail": "Email is missing or malformed." },
  { "type": "InvalidRecord",     "legacyId": 12, "detail": "Name is required." },
  { "type": "InvalidRecord",     "legacyId": 15, "detail": "Tax code must be 16 alphanumeric characters or 11 digits." },
  { "type": "InvalidRecord",     "legacyId": 25, "detail": "Tax code is required." },
  { "type": "DuplicateInSource", "legacyId": 4,  "detail": "LegacyId returned more than once; the first occurrence was kept." }
]
```

Running the sync again changes nothing (`inserted: 0`, `unchanged: 26`): the sync is idempotent.

## Scheduled sync (Azure Functions)

`CustomerSync.Functions` runs the sync on a timer (isolated worker, .NET 10). It registers exactly the same services as the API, so the schedule adds no new sync logic: the function only calls `SyncService.RunAsync` and logs the counters.

The schedule comes from the `SyncSchedule` app setting (NCRONTAB, 6 fields, seconds first), so it changes per environment without a code change. The default `0 0 2 * * *` runs every day at 02:00; use `0 * * * * *` (every minute) to try it out.

Run it locally (requires [Azure Functions Core Tools](https://learn.microsoft.com/azure/azure-functions/functions-run-local) v4):

```bash
docker compose up -d sqlserver legacy azurite cosmos   # dependencies; Azurite backs the timer
cd src/CustomerSync.Functions
cp local.settings.example.json local.settings.json     # set your SQL password; never commit this file
func start
```

Remove the two `Cosmos` settings from `local.settings.json` to run without the audit log.

## Audit log (optional)

SQL Server keeps the current customers and the counters of each run. The audit log keeps the history: for every run, which customers were inserted, which fields were overwritten (old and new value) and which discrepancies were found, in one [Cosmos DB](https://learn.microsoft.com/azure/cosmos-db/) document per run.

`docker compose up` starts the [Cosmos DB vNext emulator](https://learn.microsoft.com/azure/cosmos-db/emulator-linux) next to the other services and points the API at it. Data Explorer is on port 1234. After a sync:

```bash
curl http://localhost:5000/api/audit/runs        # recent runs, newest first
curl http://localhost:5000/api/audit/runs/2      # field-level changes of run 2
```

Sample entry after a customer was changed in the target and the sync restored it from the legacy source:

```json
{ "runId": 2, "updated": 1, "unchanged": 25,
  "changes": [ { "legacyId": 1, "field": "Name", "oldValue": "Nome cambiato", "newValue": "Customer 1" } ] }
```

It is off by default outside Compose: without `ConnectionStrings:Cosmos` the service behaves exactly as before and `/api/audit/*` returns 404. If Cosmos is down, the sync still succeeds and the failure is logged. Settings (section `Cosmos`): `DatabaseName`, `ContainerName`, `RetentionDays` (default 90), `UseEmulator` (local only). The Azure Function reads the same settings. Design notes and trade-offs: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md#audit-log-in-cosmos-db-optional).

## Develop and test

Requirements: .NET 10 SDK.

```bash
dotnet build
dotnet test
```

Test coverage: **76.7% lines · 67.7% branches** (EF Core migrations excluded). Core logic: 98.3% lines. The Cosmos DB adapter and the Azure Function have no automated tests. To reproduce:

```bash
dotnet test --collect:"XPlat Code Coverage" --settings coverlet.runsettings
```

## Tech

C#, .NET 10, ASP.NET Core Web API, Azure Functions, CoreWCF, Entity Framework Core, SQL Server, Azure Cosmos DB, xUnit, Docker Compose, GitHub Actions.
