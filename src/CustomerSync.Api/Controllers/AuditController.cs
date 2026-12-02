using CustomerSync.Core.Abstractions;
using Microsoft.AspNetCore.Mvc;

namespace CustomerSync.Api.Controllers;

/// <summary>
/// Reads the run history kept in Cosmos DB. Available only when the audit log is configured
/// (ConnectionStrings:Cosmos); otherwise every endpoint answers 404 with an explanation.
/// </summary>
[ApiController]
[Route("api/audit/runs")]
public class AuditController : ControllerBase
{
    private readonly ISyncAuditLog? _audit;
    private readonly ILogger<AuditController> _logger;

    public AuditController(ILogger<AuditController> logger, ISyncAuditLog? audit = null)
    {
        _logger = logger;
        _audit = audit;
    }

    /// <summary>Most recent runs first, without the per-customer details.</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int take = 20, CancellationToken ct = default)
    {
        if (_audit is null) return Disabled();

        try
        {
            return Ok(await _audit.ListRecentAsync(Math.Clamp(take, 1, 100), ct));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Unavailable(ex);
        }
    }

    /// <summary>One run with its field-level changes, inserted customers and discrepancies.</summary>
    [HttpGet("{runId:int}")]
    public async Task<IActionResult> Get(int runId, CancellationToken ct = default)
    {
        if (_audit is null) return Disabled();

        try
        {
            var entry = await _audit.GetAsync(runId, ct);
            return entry is null ? NotFound() : Ok(entry);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Unavailable(ex);
        }
    }

    private NotFoundObjectResult Disabled() => NotFound(new ProblemDetails
    {
        Title = "Audit log is not enabled",
        Detail = "Set ConnectionStrings:Cosmos to enable the Cosmos DB audit log."
    });

    private ObjectResult Unavailable(Exception ex)
    {
        _logger.LogError(ex, "The audit log could not be read.");
        return StatusCode(StatusCodes.Status503ServiceUnavailable, new ProblemDetails
        {
            Title = "Audit log unavailable",
            Detail = "The audit store could not be reached. The sync itself is not affected."
        });
    }
}