using Microsoft.Azure.Cosmos;

namespace CustomerSync.Infrastructure.Auditing;

/// <summary>
/// Creates the Cosmos client and the database/container on first use, not at startup.
/// A wrong connection string or an emulator that is still booting must never stop the app
/// or a sync: the failure surfaces on the first audit call, which handles it, and the next call retries.
/// </summary>
public sealed class CosmosAuditContainerProvider : IDisposable
{
    /// <summary>Partition key path. One logical partition per run: point reads by run id cost 1 RU.</summary>
    public const string PartitionKeyPath = "/runId";

    private readonly CosmosAuditOptions _options;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CosmosClient? _client;
    private Container? _container;

    public CosmosAuditContainerProvider(CosmosAuditOptions options) => _options = options;

    public async Task<Container> GetContainerAsync(CancellationToken ct = default)
    {
        if (_container is not null) return _container;

        await _gate.WaitAsync(ct);
        try
        {
            if (_container is not null) return _container;

            _client ??= CreateClient();

            // In production, create database and container with infrastructure-as-code and set throughput there.
            var database = (await _client.CreateDatabaseIfNotExistsAsync(_options.DatabaseName, cancellationToken: ct)).Database;
            var properties = new ContainerProperties(_options.ContainerName, PartitionKeyPath)
            {
                DefaultTimeToLive = _options.RetentionDays > 0 ? _options.RetentionDays * 24 * 60 * 60 : null
            };
            _container = (await database.CreateContainerIfNotExistsAsync(properties, cancellationToken: ct)).Container;
            return _container;
        }
        finally
        {
            _gate.Release();
        }
    }

    private CosmosClient CreateClient()
    {
        var clientOptions = new CosmosClientOptions
        {
            ApplicationName = "CustomerSync",
            SerializerOptions = new CosmosSerializationOptions
            {
                PropertyNamingPolicy = CosmosPropertyNamingPolicy.CamelCase
            }
        };

        if (_options.UseEmulator)
        {
            // The vNext emulator only speaks gateway mode over HTTPS with a self-signed certificate.
            clientOptions.ConnectionMode = ConnectionMode.Gateway;
            clientOptions.LimitToEndpoint = true;
            clientOptions.HttpClientFactory = () => new HttpClient(new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
            });
        }

        return new CosmosClient(_options.ConnectionString, clientOptions);
    }

    public void Dispose()
    {
        _client?.Dispose();
        _gate.Dispose();
    }
}