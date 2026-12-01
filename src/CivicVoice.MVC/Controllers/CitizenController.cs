using System.Security.Claims;
using CivicVoice.Application.DTOs;
using CivicVoice.Application.Interfaces;
using CivicVoice.Domain.Enums;
using CivicVoice.Web.Services;
using CivicVoice.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicVoice.Web.Controllers;

[Authorize(Roles = "Citizen")]
public sealed class CitizenController(
    IGrievanceService grievanceService,
    CivicVoiceApiClient apiClient,
    IConfiguration configuration) : Controller
{
    private readonly bool _serviceApisEnabled = configuration.GetValue<bool>("ServiceApiIntegration:Enabled");

    [HttpGet("/citizen")]
    [HttpGet("/citizen/dashboard")]
    public async Task<IActionResult> Dashboard(CancellationToken ct)
    {
        var citizenId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(citizenId))
        {
            return Challenge();
        }

        IReadOnlyList<CivicVoice.Domain.Entities.Grievance> grievances;
        if (_serviceApisEnabled)
        {
            var apiGrievances = await apiClient.GetMyGrievancesAsync(new ApiGrievanceSearch(), ct);
            var wards = await apiClient.GetWardsAsync(ct);
            var categories = await apiClient.GetCategoriesAsync(ct);
            var departments = await apiClient.GetDepartmentsAsync(ct);
            grievances = ApiGrievanceMapper.ToDomain(apiGrievances, wards, categories, departments);
        }
        else
        {
            grievances = (await grievanceService.SearchGrievancesAsync(
                new GrievanceSearchDto { CitizenId = citizenId }, ct)).ToList();
        }

        var recent = grievances
            .OrderByDescending(grievance => grievance.CreatedAt)
            .ThenByDescending(grievance => grievance.GrievanceId)
            .Take(5)
            .ToList();

        return View(new CitizenDashboardViewModel
        {
            DisplayName = User.FindFirstValue(ClaimTypes.GivenName) ?? User.Identity?.Name ?? "Citizen",
            TotalGrievances = grievances.Count,
            PendingGrievances = grievances.Count(grievance =>
                grievance.Status is GrievanceStatus.Submitted or GrievanceStatus.Assigned),
            InProgressGrievances = grievances.Count(grievance =>
                grievance.Status == GrievanceStatus.InProgress),
            ResolvedGrievances = grievances.Count(grievance =>
                grievance.Status == GrievanceStatus.Resolved),
            RecentGrievances = recent
        });
    }
}
