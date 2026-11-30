using CustomerSync.Core.Sync;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
 
namespace CustomerSync.Functions;
 
public class SyncTimerFunction(SyncService syncService, ILogger<SyncTimerFunction> logger)
{
    // The schedule is read from the "SyncSchedule" app setting (NCRONTAB, 6 fields),
    // so it can change per environment without touching the code.
    [Function("ScheduledCustomerSync")]
    public async Task Run([TimerTrigger("%SyncSchedule%")] TimerInfo timer, CancellationToken ct)
    {
        logger.LogInformation("Scheduled sync started.");
 
        var run = await syncService.RunAsync(ct);
 
        logger.LogInformation(
            "Scheduled sync completed: {Inserted} inserted, {Updated} updated, {Unchanged} unchanged, {Discrepancies} discrepancies.",
            run.Inserted, run.Updated, run.Unchanged, run.Discrepancies.Count);
    }
}
 