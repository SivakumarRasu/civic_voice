using CivicVoice.Application.Interfaces;
using CivicVoice.Domain.Enums;
using CivicVoice.Web.Services;
using CivicVoice.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CivicVoice.Web.Controllers;

[Authorize(Roles = "Commissioner")]
public class CommissionerController : Controller
{
    private readonly IGrievanceService _grievanceService;
    private readonly IDepartmentService _departmentService;
    private readonly ICategoryService _categoryService;
    private readonly CivicVoiceApiClient _apiClient;
    private readonly bool _serviceApisEnabled;

    public CommissionerController(
        IGrievanceService grievanceService,
        IDepartmentService departmentService,
        ICategoryService categoryService,
        CivicVoiceApiClient apiClient,
        IConfiguration configuration)
    {
        _grievanceService = grievanceService;
        _departmentService = departmentService;
        _categoryService = categoryService;
        _apiClient = apiClient;
        _serviceApisEnabled = configuration.GetValue<bool>("ServiceApiIntegration:Enabled");
    }

    [HttpGet("/commissioner")]
    [HttpGet("/commissioner/dashboard")]
    public async Task<IActionResult> Dashboard(CancellationToken ct)
    {
        if (_serviceApisEnabled)
        {
            var apiGrievances = await _apiClient.GetGrievancesAsync(new ApiGrievanceSearch(), ct);
            var departments = await _apiClient.GetDepartmentsAsync(ct);
            var wards = await _apiClient.GetWardsAsync(ct);
            var categories = await _apiClient.GetCategoriesAsync(ct);
            var grievances = ApiGrievanceMapper.ToDomain(apiGrievances, wards, categories, departments);
            var now = DateTime.UtcNow;
            var vmFromApi = new CommissionerDashboardViewModel
            {
                GlobalStats = new DashboardStats
                {
                    TotalGrievances = grievances.Count,
                    OpenGrievances = grievances.Count(grievance =>
                        grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected),
                    ResolvedGrievances = grievances.Count(grievance =>
                        grievance.Status == GrievanceStatus.Resolved),
                    SlaBreach = grievances.Count(grievance =>
                        grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected &&
                        grievance.DueAt < now)
                },
                DepartmentReports = new CivicVoice.Application.DTOs.DepartmentReportDto
                {
                    Items = departments.Select(department =>
                    {
                        var departmentGrievances = grievances
                            .Where(grievance => grievance.Category?.DepartmentId == department.Id)
                            .ToList();
                        return new CivicVoice.Application.DTOs.DepartmentReportItem
                        {
                            DepartmentId = department.Id,
                            DepartmentName = department.Name,
                            TotalGrievances = departmentGrievances.Count,
                            OpenGrievances = departmentGrievances.Count(grievance =>
                                grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected),
                            ResolvedGrievances = departmentGrievances.Count(grievance =>
                                grievance.Status == GrievanceStatus.Resolved),
                            SlaBreach = departmentGrievances.Count(grievance =>
                                grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected &&
                                grievance.DueAt < now)
                        };
                    }).ToList()
                },
                OverdueGrievances = grievances.Where(grievance =>
                    grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected &&
                    grievance.DueAt < now).ToList()
            };
            return View(vmFromApi);
        }

        var stats = await _grievanceService.GetDashboardStatsAsync(ct);
        var deptReports = await _departmentService.GetDepartmentReportAsync(ct);
        var overdue = await _grievanceService.GetOverdueGrievancesAsync(ct);

        var vm = new CommissionerDashboardViewModel
        {
            GlobalStats = stats,
            DepartmentReports = deptReports,
            OverdueGrievances = overdue
        };

        return View(vm);
    }

    [HttpGet("/commissioner/sla")]
    public async Task<IActionResult> SlaAnalytics(
        DateTime? fromUtc,
        DateTime? toUtc,
        int? departmentId,
        int? categoryId,
        GrievanceStatus? status,
        CancellationToken ct)
    {
        var departmentOptions = _serviceApisEnabled
            ? (await _apiClient.GetDepartmentsAsync(ct)).Select(department =>
                new SelectListItem(department.Name, department.Id.ToString(), department.Id == departmentId)).ToList()
            : (await _departmentService.GetAllDepartmentsAsync(ct)).Select(department =>
                new SelectListItem(department.Name, department.DepartmentId.ToString(), department.DepartmentId == departmentId)).ToList();
        var categoryOptions = _serviceApisEnabled
            ? (await _apiClient.GetCategoriesAsync(ct)).Select(category =>
                new SelectListItem(category.Name, category.Id.ToString(), category.Id == categoryId)).ToList()
            : (await _categoryService.GetAllWithDepartmentsAsync(ct)).Select(category =>
                new SelectListItem(category.Name, category.CategoryId.ToString(), category.CategoryId == categoryId)).ToList();

        if (_serviceApisEnabled)
        {
            var analytics = await _apiClient.GetSlaAnalyticsAsync(
                fromUtc, toUtc, departmentId, categoryId, status, ct);
            var departmentNames = departmentOptions.ToDictionary(
                item => int.Parse(item.Value!), item => item.Text!);
            return View(new SlaAnalyticsViewModel
            {
                TotalTracked = analytics.TotalTracked,
                ActiveCases = analytics.ActiveCases,
                ApproachingDeadline = analytics.ApproachingDeadline,
                BreachedCases = analytics.BreachedCases,
                ResolvedCases = analytics.ResolvedCases,
                ResolvedOnTime = analytics.ResolvedOnTime,
                CompliancePercentage = analytics.CompliancePercentage,
                AverageResolutionHours = analytics.AverageResolutionHours,
                Departments = analytics.Departments.Select(metric => metric with
                {
                    DepartmentName = departmentNames.GetValueOrDefault(
                        metric.DepartmentId, $"Department #{metric.DepartmentId}")
                }).ToList(),
                Trends = analytics.Trends,
                RecentEscalations = analytics.RecentEscalations,
                Breaches = analytics.Breaches,
                FromUtc = fromUtc,
                ToUtc = toUtc,
                DepartmentId = departmentId,
                CategoryId = categoryId,
                Status = status,
                DepartmentsOptions = departmentOptions,
                CategoriesOptions = categoryOptions
            });
        }

        var grievances = (await _grievanceService.SearchGrievancesAsync(
            new CivicVoice.Application.DTOs.GrievanceSearchDto
            {
                DepartmentId = departmentId
            }, ct))
            .Where(grievance => !fromUtc.HasValue || grievance.CreatedAt >= fromUtc.Value.ToUniversalTime())
            .Where(grievance => !toUtc.HasValue || grievance.CreatedAt <= toUtc.Value.ToUniversalTime())
            .Where(grievance => !categoryId.HasValue || grievance.CategoryId == categoryId.Value)
            .Where(grievance => !status.HasValue || grievance.Status == status.Value)
            .ToList();

        var active = grievances.Where(grievance =>
            grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected).ToList();
        var breaches = active.Where(grievance => grievance.DueAt < DateTime.UtcNow).ToList();
        var resolved = grievances.Where(grievance => grievance.Status == GrievanceStatus.Resolved).ToList();
        var departmentReports = grievances
            .GroupBy(grievance => new
            {
                grievance.Category?.DepartmentId,
                Name = grievance.Category?.Department?.Name ?? "Department"
            })
            .Select(group => new ApiSlaDepartmentMetric(
                group.Key.DepartmentId ?? 0,
                group.Key.Name,
                group.Count(),
                group.Count(grievance => grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected),
                group.Count(grievance => grievance.Status == GrievanceStatus.Resolved),
                group.Count(grievance => grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected &&
                                          grievance.DueAt < DateTime.UtcNow)))
            .ToList();

        return View(new SlaAnalyticsViewModel
        {
            TotalTracked = grievances.Count,
            ActiveCases = active.Count,
            ApproachingDeadline = active.Count(grievance =>
                grievance.DueAt >= DateTime.UtcNow && grievance.DueAt <= DateTime.UtcNow.AddHours(24)),
            BreachedCases = breaches.Count,
            ResolvedCases = resolved.Count,
            CompliancePercentage = null,
            Departments = departmentReports,
            FromUtc = fromUtc,
            ToUtc = toUtc,
            DepartmentId = departmentId,
            CategoryId = categoryId,
            Status = status,
            DepartmentsOptions = departmentOptions,
            CategoriesOptions = categoryOptions,
            DataUnavailableMessage = "SLA tracking history, escalation history, and reliable resolution timestamps are not available in standalone mode."
        });
    }
}
