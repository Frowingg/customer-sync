using CustomerSync.Core.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CustomerSync.Infrastructure.Auditing;

public static class CosmosAuditServiceCollectionExtensions
{
    /// <summary>
    /// Turns the audit log on when <c>ConnectionStrings:Cosmos</c> is set; does nothing otherwise.
    /// Call it after <c>AddInfrastructure</c>. Other settings live under the <c>Cosmos</c> section.
    /// </summary>
    public static IServiceCollection AddCosmosAuditIfConfigured(
        this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Cosmos");
        if (string.IsNullOrWhiteSpace(connectionString)) return services;

        var options = new CosmosAuditOptions();
        configuration.GetSection("Cosmos").Bind(options);
        options.ConnectionString = connectionString;

        return services.AddCosmosAudit(options);
    }

    public static IServiceCollection AddCosmosAudit(this IServiceCollection services, CosmosAuditOptions options)
    {
        var registered = services.LastOrDefault(d => d.ServiceType == typeof(ICustomerStore))
            ?? throw new InvalidOperationException(
                "No ICustomerStore is registered. Call AddInfrastructure before AddCosmosAudit.");
        var storeType = registered.ImplementationType
            ?? throw new InvalidOperationException(
                "The registered ICustomerStore must be registered by type so it can be decorated.");

        services.Remove(registered);

        services.AddSingleton(options);
        services.AddSingleton<CosmosAuditContainerProvider>();
        services.AddSingleton<ISyncAuditLog, CosmosSyncAuditLog>();
        services.AddScoped<ICustomerStore>(sp => new AuditingCustomerStore(
            (ICustomerStore)ActivatorUtilities.CreateInstance(sp, storeType),
            sp.GetRequiredService<ISyncAuditLog>(),
            sp.GetRequiredService<ILogger<AuditingCustomerStore>>()));

        return services;
    }
}