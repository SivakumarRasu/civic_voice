using CivicVoice.Shared.Security;
using CivicVoice.Shared.Contracts;
using CivicVoice.Status.API.Models;
using CivicVoice.Status.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicVoice.Status.API.Controllers;

[ApiController]
[Route("api")]
[Route("api/v1")]
public sealed class StatusController(StatusService service) : ControllerBase
{
    [HttpGet("status/{grievanceId:int}/history")]
    [Authorize(Roles = "Commissioner,DepartmentOfficer")]
    public Task<IReadOnlyList<StatusHistoryResponse>> GetHistory(int grievanceId, CancellationToken ct) =>
        service.GetHistoryAsync(grievanceId, ct);

    [HttpPost("status/history")]
    [Authorize(Policy = ApiPolicies.Service)]
    public async Task<IActionResult> Record([FromBody] RecordStatusRequest request, CancellationToken ct)
    {
        await service.RecordAsync(request, ct);
        return Accepted();
    }

    [HttpGet("sla/breaches")]
    [Authorize(Policy = ApiPolicies.CommissionerOrService)]
    public Task<IReadOnlyList<SlaBreachResponse>> GetBreaches(
        [FromQuery] int? departmentId, CancellationToken ct) =>
        service.GetBreachesAsync(departmentId, DateTime.UtcNow, ct);

    [HttpGet("sla/report")]
    [Authorize(Roles = "Commissioner")]
    public Task<IReadOnlyList<SlaReportItem>> GetReport(CancellationToken ct) =>
        service.GetReportAsync(DateTime.UtcNow, ct);

    [HttpGet("sla/analytics")]
    [Authorize(Roles = "Commissioner")]
    public Task<SlaAnalyticsResponse> GetAnalytics(
        [FromQuery] DateTime? fromUtc,
        [FromQuery] DateTime? toUtc,
        [FromQuery] int? departmentId,
        [FromQuery] int? categoryId,
        [FromQuery] GrievanceStatusCode? status,
        CancellationToken ct) =>
        service.GetAnalyticsAsync(
            fromUtc, toUtc, departmentId, categoryId, status, DateTime.UtcNow, ct);

    [HttpPost("sla/escalate")]
    [Authorize(Policy = ApiPolicies.CommissionerOrService)]
    public async Task<ActionResult<EscalationResponse>> Escalate(
        [FromBody] EscalateSlaRequest request, CancellationToken ct)
    {
        var escalatedBy = User.HasClaim("service", "true")
            ? "civicvoice-service"
            : User.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(escalatedBy))
        {
            return Forbid();
        }

        var result = await service.EscalateAsync(
            request.EventId, request.GrievanceId, request.Reason, escalatedBy, DateTime.UtcNow, ct);
        return Ok(result);
    }
}
