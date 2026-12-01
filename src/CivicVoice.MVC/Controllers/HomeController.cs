using System.Diagnostics;
using CivicVoice.Domain.Enums;
using CivicVoice.Application.Interfaces;
using CivicVoice.Web.Models;
using CivicVoice.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicVoice.Web.Controllers;

public class HomeController : Controller
{
    private readonly IGrievanceService _grievanceService;
    private readonly ILogger<HomeController> _logger;
    private readonly CivicVoiceApiClient _apiClient;
    private readonly bool _serviceApisEnabled;

    public HomeController(
        IGrievanceService grievanceService,
        ILogger<HomeController> logger,
        CivicVoiceApiClient apiClient,
        IConfiguration configuration)
    {
        _grievanceService = grievanceService;
        _logger = logger;
        _apiClient = apiClient;
        _serviceApisEnabled = configuration.GetValue<bool>("ServiceApiIntegration:Enabled");
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            if (User.IsInRole("Commissioner"))
            {
                return RedirectToAction("Dashboard", "Commissioner");
            }

            if (User.IsInRole("DepartmentOfficer"))
            {
                return RedirectToAction("Dashboard", "Officer");
            }

            if (User.IsInRole("Citizen"))
            {
                return RedirectToAction("Dashboard", "Citizen");
            }
        }

        if (_serviceApisEnabled)
        {
            var apiGrievances = await _apiClient.GetPublicGrievancesAsync(ct);
            var wards = await _apiClient.GetWardsAsync(ct);
            var categories = await _apiClient.GetCategoriesAsync(ct);
            var departments = await _apiClient.GetDepartmentsAsync(ct);
            var grievances = ApiGrievanceMapper.ToDomain(apiGrievances, wards, categories, departments);
            var now = DateTime.UtcNow;
            ViewBag.Stats = new DashboardStats
            {
                TotalGrievances = grievances.Count,
                OpenGrievances = grievances.Count(grievance =>
                    grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected),
                ResolvedGrievances = grievances.Count(grievance => grievance.Status == GrievanceStatus.Resolved),
                SlaBreach = grievances.Count(grievance =>
                    grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected &&
                    grievance.DueAt < now)
            };
            ViewBag.RecentGrievances = grievances
                .OrderByDescending(grievance => grievance.CreatedAt)
                .ThenByDescending(grievance => grievance.GrievanceId)
                .Take(5)
                .ToList();
            return View();
        }

        // Real database statistics
        var stats = await _grievanceService.GetDashboardStatsAsync(ct);
        var recent = (await _grievanceService.SearchGrievancesAsync(new Application.DTOs.GrievanceSearchDto(), ct))
            .Take(5)
            .ToList();

        ViewBag.Stats = stats;
        ViewBag.RecentGrievances = recent;

        return View();
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
