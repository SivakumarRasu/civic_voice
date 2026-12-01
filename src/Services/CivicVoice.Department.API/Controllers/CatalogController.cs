using CivicVoice.Department.API.Models;
using CivicVoice.Department.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicVoice.Department.API.Controllers;

[ApiController]
[Route("api")]
[Route("api/v1")]
public sealed class CatalogController(DepartmentService service) : ControllerBase
{
    [HttpGet("categories")]
    [AllowAnonymous]
    public Task<IReadOnlyList<CategoryResponse>> GetCategories(CancellationToken ct) =>
        service.GetCategoriesAsync(ct);

    [HttpPost("categories")]
    [Authorize(Roles = "Commissioner")]
    public async Task<ActionResult<CategoryResponse>> CreateCategory(
        [FromBody] CreateCategoryRequest request, CancellationToken ct)
    {
        var category = await service.CreateCategoryAsync(request, ct);
        return CreatedAtAction(nameof(GetCategories), category);
    }

    [HttpGet("wards")]
    [AllowAnonymous]
    public Task<IReadOnlyList<WardResponse>> GetWards(CancellationToken ct) =>
        service.GetWardsAsync(ct);

    [HttpPost("wards")]
    [Authorize(Roles = "Commissioner")]
    public async Task<ActionResult<WardResponse>> CreateWard(
        [FromBody] CreateWardRequest request, CancellationToken ct)
    {
        var ward = await service.CreateWardAsync(request, ct);
        return CreatedAtAction(nameof(GetWards), ward);
    }
}
