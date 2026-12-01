using System.Security.Claims;
using CivicVoice.Grievance.API.Models;
using CivicVoice.Grievance.API.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicVoice.Grievance.API.Controllers;

[ApiController]
[Route("api/grievances")]
[Route("api/v1/grievances")]
public sealed class GrievancesController(
    GrievanceService service,
    IBlobAttachmentStorage blobStorage) : ControllerBase
{
    [HttpPost("attachments")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [Authorize(Roles = "Citizen")]
    public async Task<ActionResult<PhotographMetadataRequest>> UploadAttachment(
        [FromForm] IFormFile file, CancellationToken ct)
    {
        var citizenId = User.FindFirstValue("sub");
        if (string.IsNullOrWhiteSpace(citizenId))
        {
            return Forbid();
        }

        return Ok(await blobStorage.UploadAsync(file, citizenId, ct));
    }

    [HttpPost]
    [Authorize(Roles = "Citizen")]
    public async Task<ActionResult<GrievanceResponse>> Create(
        [FromBody] CreateGrievanceRequest request, CancellationToken ct)
    {
        var citizenId = User.FindFirstValue("sub");
        if (string.IsNullOrWhiteSpace(citizenId))
        {
            return Forbid();
        }

        var grievance = await service.CreateAsync(request, citizenId, ct);
        SetEntityTag(grievance.RowVersion);
        return CreatedAtAction(nameof(GetById), new { id = grievance.Id }, grievance);
    }

    [HttpGet]
    [Authorize(Roles = "DepartmentOfficer,Commissioner")]
    public async Task<ActionResult<PagedResponse<GrievanceResponse>>> Get(
        [FromQuery] GrievanceListQuery query, CancellationToken ct)
    {
        if (User.IsInRole("DepartmentOfficer"))
        {
            var userId = User.FindFirstValue("sub");
            if (!query.DepartmentId.HasValue || string.IsNullOrWhiteSpace(userId) ||
                !await service.IsOfficerInDepartmentAsync(userId, query.DepartmentId.Value, ct))
            {
                return Forbid();
            }
        }

        var page = await service.SearchAsync(query, null, ct);
        return Ok(ApplyPrivacyMask(page));
    }

    [HttpGet("department/{departmentId:int}")]
    [Authorize(Roles = "DepartmentOfficer,Commissioner")]
    public Task<ActionResult<PagedResponse<GrievanceResponse>>> GetByDepartment(
        int departmentId, [FromQuery] GrievanceListQuery query, CancellationToken ct)
    {
        query.DepartmentId = departmentId;
        return Get(query, ct);
    }

    [HttpGet("my")]
    [Authorize(Roles = "Citizen")]
    public async Task<ActionResult<PagedResponse<GrievanceResponse>>> GetMine(
        [FromQuery] GrievanceListQuery query, CancellationToken ct)
    {
        var citizenId = User.FindFirstValue("sub");
        if (string.IsNullOrWhiteSpace(citizenId))
        {
            return Forbid();
        }

        return Ok(await service.SearchAsync(query, citizenId, ct));
    }

    [HttpGet("{id:int}")]
    [Authorize]
    public async Task<ActionResult<GrievanceResponse>> GetById(int id, CancellationToken ct)
    {
        var grievance = await service.GetAsync(id, ct);
        if (grievance is null)
        {
            return NotFound();
        }

        if (!await CanReadAsync(grievance, ct))
        {
            return User.IsInRole("Citizen") ? NotFound() : Forbid();
        }

        SetEntityTag(grievance.RowVersion);
        return Ok(ApplyPrivacyMask(grievance));
    }

    [HttpPut("{id:int}/status")]
    [Authorize(Roles = "DepartmentOfficer,Commissioner")]
    public async Task<ActionResult<GrievanceResponse>> UpdateStatus(
        int id, [FromBody] UpdateGrievanceStatusRequest request, CancellationToken ct)
    {
        var userId = User.FindFirstValue("sub");
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Forbid();
        }

        if (User.IsInRole("DepartmentOfficer"))
        {
            var current = await service.GetAsync(id, ct);
            if (current is null)
            {
                return NotFound();
            }

            if (!await service.IsAssignedOfficerAsync(id, current.DepartmentId, userId, ct))
            {
                return Forbid();
            }
        }

        var ifMatch = Request.Headers["If-Match"].ToString();
        if (string.IsNullOrWhiteSpace(ifMatch))
        {
            return StatusCode(StatusCodes.Status428PreconditionRequired,
                new ProblemDetails { Status = 428, Title = "If-Match header required" });
        }

        var version = ParseEntityTag(ifMatch);
        if (version is null)
        {
            return BadRequest(new ProblemDetails { Status = 400, Title = "Invalid If-Match header" });
        }

        var updated = await service.UpdateStatusAsync(
            id, request.Status, userId, userId, version, ct);
        SetEntityTag(updated.RowVersion);
        return Ok(updated);
    }

    [HttpPost("{id:int}/feedback")]
    [Authorize(Roles = "Citizen")]
    public async Task<ActionResult<FeedbackResponse>> SubmitFeedback(
        int id, [FromBody] SubmitFeedbackRequest request, CancellationToken ct)
    {
        var citizenId = User.FindFirstValue("sub");
        if (string.IsNullOrWhiteSpace(citizenId))
        {
            return Forbid();
        }

        var feedback = await service.SubmitFeedbackAsync(
            id, citizenId, request.Rating, request.Comments, ct);
        return CreatedAtAction(nameof(GetFeedback), new { id }, feedback);
    }

    [HttpGet("{id:int}/feedback")]
    [Authorize]
    public async Task<ActionResult<IReadOnlyList<FeedbackResponse>>> GetFeedback(int id, CancellationToken ct)
    {
        var grievance = await service.GetAsync(id, ct);
        if (grievance is null)
        {
            return NotFound();
        }

        if (!await CanReadAsync(grievance, ct))
        {
            return User.IsInRole("Citizen") ? NotFound() : Forbid();
        }

        var feedback = await service.GetFeedbackAsync(id, ct);
        if (grievance.IsAnonymous && User.IsInRole("DepartmentOfficer"))
        {
            feedback = feedback.Select(x => x with { CitizenId = string.Empty }).ToList();
        }

        return Ok(feedback);
    }

    private async Task<bool> CanReadAsync(GrievanceResponse grievance, CancellationToken ct)
    {
        if (User.IsInRole("Commissioner"))
        {
            return true;
        }

        var userId = User.FindFirstValue("sub");
        if (string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        if (User.IsInRole("Citizen"))
        {
            return await service.IsOwnerAsync(grievance.Id, userId, ct);
        }

        return User.IsInRole("DepartmentOfficer") &&
            await service.IsAssignedOfficerAsync(grievance.Id, grievance.DepartmentId, userId, ct);
    }

    private PagedResponse<GrievanceResponse> ApplyPrivacyMask(PagedResponse<GrievanceResponse> page)
    {
        if (!User.IsInRole("DepartmentOfficer"))
        {
            return page;
        }

        return page with
        {
            Items = page.Items.Select(ApplyPrivacyMask).ToList()
        };
    }

    private GrievanceResponse ApplyPrivacyMask(GrievanceResponse grievance) =>
        User.IsInRole("DepartmentOfficer") && grievance.IsAnonymous
            ? grievance with { CitizenId = string.Empty }
            : grievance;

    private void SetEntityTag(string rowVersion) =>
        Response.Headers["ETag"] = $"\"{rowVersion}\"";

    private static byte[]? ParseEntityTag(string entityTag)
    {
        var tag = entityTag.Trim();
        if (tag.StartsWith("W/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (tag.Length >= 2 && tag[0] == '"' && tag[^1] == '"')
        {
            tag = tag[1..^1];
        }

        try
        {
            return Convert.FromBase64String(tag);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
