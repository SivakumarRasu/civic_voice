using CivicVoice.Department.API.Models;
using CivicVoice.Department.API.Services;
using CivicVoice.Shared.Contracts;
using CivicVoice.Shared.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicVoice.Department.API.Controllers;

[ApiController]
[Route("api/departments")]
[Route("api/v1/departments")]
public sealed class DepartmentsController(DepartmentService service) : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    public Task<IReadOnlyList<DepartmentResponse>> Get(CancellationToken ct) => service.GetDepartmentsAsync(ct);

    [HttpGet("mine")]
    [Authorize(Roles = "DepartmentOfficer")]
    public async Task<ActionResult<IReadOnlyList<DepartmentResponse>>> GetMine(CancellationToken ct)
    {
        var officerId = User.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(officerId))
        {
            return Forbid();
        }

        return Ok(await service.GetOfficerDepartmentsAsync(officerId, ct));
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<ActionResult<DepartmentResponse>> GetById(int id, CancellationToken ct)
    {
        var department = await service.GetDepartmentAsync(id, ct);
        return department is null ? NotFound() : Ok(department);
    }

    [HttpPost("route")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(CategoryRouteResponse), StatusCodes.Status200OK)]
    public Task<CategoryRouteResponse> Route([FromBody] RouteRequest request, CancellationToken ct) =>
        service.RouteAsync(request, ct);

    [HttpGet("{id:int}/officers/{officerId}")]
    [Authorize(Policy = ApiPolicies.Service)]
    public async Task<IActionResult> IsOfficerInDepartment(int id, string officerId, CancellationToken ct)
    {
        var exists = await service.IsOfficerInDepartmentAsync(officerId, id, ct);
        return exists ? Ok() : NotFound();
    }

    [HttpGet("{id:int}/workload")]
    [Authorize]
    public async Task<ActionResult<DepartmentWorkloadResponse>> Workload(int id, CancellationToken ct)
    {
        if (!await CanAccessDepartmentAsync(id, ct))
        {
            return Forbid();
        }

        return Ok(await service.GetWorkloadAsync(id, ct));
    }

    [HttpPost]
    [Authorize(Roles = "Commissioner")]
    public async Task<ActionResult<DepartmentResponse>> Create(
        [FromBody] CreateDepartmentRequest request, CancellationToken ct)
    {
        var department = await service.CreateDepartmentAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = department.Id }, department);
    }

    [HttpPost("{id:int}/officers")]
    [Authorize(Roles = "Commissioner")]
    public async Task<IActionResult> RegisterOfficer(
        int id, [FromBody] OfficerDepartmentRequest request, CancellationToken ct)
    {
        await service.RegisterOfficerAsync(id, request.OfficerId.Trim(), ct);
        return NoContent();
    }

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
