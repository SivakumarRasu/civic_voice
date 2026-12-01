using CivicVoice.Department.API.Models;
using CivicVoice.Department.API.Services;
using CivicVoice.Shared.Contracts;
using CivicVoice.Shared.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicVoice.Department.API.Controllers;

[ApiController]
[Route("api/assignments")]
[Route("api/v1/assignments")]
[Authorize]
public sealed class AssignmentsController(DepartmentService service) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = ApiPolicies.CommissionerOrService)]
    public async Task<ActionResult<AssignmentResponse>> Create(
        [FromBody] CreateAssignmentRequest request, CancellationToken ct)
    {
        var assignment = await service.AssignAsync(request, ct);
        return Ok(assignment);
    }

    [HttpPost("grievance-status")]
    [Authorize(Policy = ApiPolicies.Service)]
    public async Task<IActionResult> CompleteForStatus(
        [FromBody] GrievanceStatusChanged statusChanged, CancellationToken ct)
    {
        await service.CompleteAssignmentsAsync(statusChanged, ct);
        return Accepted();
    }

    [HttpGet("department/{id:int}")]
    public async Task<ActionResult<IReadOnlyList<AssignmentResponse>>> GetByDepartment(
        int id, CancellationToken ct)
    {
        if (!await CanAccessDepartmentAsync(id, ct))
        {
            return Forbid();
        }

        return Ok(await service.GetDepartmentAssignmentsAsync(id, ct));
    }

    [HttpGet("grievance/{grievanceId:int}")]
    [Authorize(Policy = ApiPolicies.Service)]
    public Task<IReadOnlyList<AssignmentResponse>> GetByGrievance(int grievanceId, CancellationToken ct) =>
        service.GetGrievanceAssignmentsAsync(grievanceId, ct);

    private async Task<bool> CanAccessDepartmentAsync(int departmentId, CancellationToken ct)
    {
        if (User.IsInRole("Commissioner") || User.HasClaim("service", "true"))
        {
            return true;
        }

        var userId = User.FindFirst("sub")?.Value;
        return User.IsInRole("DepartmentOfficer") &&
            !string.IsNullOrWhiteSpace(userId) &&
            await service.IsOfficerInDepartmentAsync(userId, departmentId, ct);
    }
}
