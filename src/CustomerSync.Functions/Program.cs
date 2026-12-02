using CustomerSync.Core.Sync;
using CustomerSync.Infrastructure;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using CustomerSync.Infrastructure.Auditing;

 
var builder = FunctionsApplication.CreateBuilder(args);
 
var connectionString = builder.Configuration["ConnectionStrings:Default"]
    ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
var legacyUrl = builder.Configuration["LegacyService:Url"]
    ?? throw new InvalidOperationException("LegacyService:Url is not configured.");
 
// Same registrations as the API: the Function reuses Core and Infrastructure as they are.
builder.Services.AddInfrastructure(connectionString, legacyUrl);
builder.Services.AddCosmosAuditIfConfigured(builder.Configuration); // no-op unless ConnectionStrings:Cosmos is set
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<SyncService>();
 
builder.Build().Run();
 