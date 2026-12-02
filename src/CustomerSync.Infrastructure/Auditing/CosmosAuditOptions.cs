namespace CustomerSync.Infrastructure.Auditing;

public class CosmosAuditOptions
{
    /// <summary>Taken from <c>ConnectionStrings:Cosmos</c>. Empty means the audit log is disabled.</summary>
    public string ConnectionString { get; set; } = "";

    public string DatabaseName { get; set; } = "customersync";

    public string ContainerName { get; set; } = "sync-audit";

    /// <summary>Audit entries expire after this many days (container TTL). 0 or less keeps them forever.</summary>
    public int RetentionDays { get; set; } = 90;

    /// <summary>
    /// Local emulator mode: gateway connection and acceptance of the emulator's self-signed certificate.
    /// Never enable this against a real account.
    /// </summary>
    public bool UseEmulator { get; set; }
}