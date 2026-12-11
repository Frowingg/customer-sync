# Roadmap

- [x] 1. Solution skeleton, Docker Compose, CI
- [x] 2. Legacy SOAP service (CoreWCF) with seeded data and anomalies
- [x] 3. Core: model, validator, comparer, `SyncService` + unit tests
- [x] 4. Infrastructure: EF Core + migrations, SOAP client
- [x] 5. API endpoints + Swagger + health check
- [x] 6. API tests (`WebApplicationFactory`)
- [x] 7. README polish: diagram, screenshots, sample run output
- [x] 8. Optional Cosmos DB audit log with field-level run history
- [x] 9. Scheduled sync with an Azure Function (timer trigger)

## Possible next steps

- Incremental sync (`modifiedSince`)
- Scheduled background worker
- Retry policy (Polly) on the SOAP client
- Structured logging and correlation id per run
