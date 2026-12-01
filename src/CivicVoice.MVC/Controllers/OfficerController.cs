using CivicVoice.Application.Interfaces;
using System.Security.Claims;
using CivicVoice.Domain.Enums;
using CivicVoice.Web.Services;
using CivicVoice.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicVoice.Web.Controllers;

[Authorize(Roles = "DepartmentOfficer,Commissioner")]
public class OfficerController : Controller
{
    private readonly IGrievanceService _grievanceService;
    private readonly IDepartmentService _departmentService;
    private readonly IAssignmentRepository _assignmentRepository;
    private readonly CivicVoiceApiClient _apiClient;
    private readonly bool _serviceApisEnabled;

    public OfficerController(
        IGrievanceService grievanceService,
        IDepartmentService departmentService,
        IAssignmentRepository assignmentRepository,
        CivicVoiceApiClient apiClient,
        IConfiguration configuration)
    {
        _grievanceService = grievanceService;
        _departmentService = departmentService;
        _assignmentRepository = assignmentRepository;
        _apiClient = apiClient;
        _serviceApisEnabled = configuration.GetValue<bool>("ServiceApiIntegration:Enabled");
    }

    [HttpGet("/officer")]
    [HttpGet("/officer/dashboard")]
    public async Task<IActionResult> Dashboard(int? departmentId, GrievanceStatus? status, CancellationToken ct)
    {
        if (_serviceApisEnabled)
        {
            var serviceIsCommissioner = User.IsInRole("Commissioner");
            var apiDepartments = serviceIsCommissioner
                ? await _apiClient.GetDepartmentsAsync(ct)
                : await _apiClient.GetMyDepartmentsAsync(ct);
            var targetApiDepartment = departmentId.HasValue
                ? apiDepartments.SingleOrDefault(department => department.Id == departmentId.Value)
                : apiDepartments.FirstOrDefault();
            if (targetApiDepartment is null)
            {
                return Forbid();
            }

            var apiGrievances = await _apiClient.GetDepartmentGrievancesAsync(
                targetApiDepartment.Id,
                new ApiGrievanceSearch(DepartmentId: targetApiDepartment.Id),
                ct);
            IReadOnlyList<ApiGrievance> assignedGrievances = apiGrievances;
            if (!serviceIsCommissioner)
            {
                var officerId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
                var serviceAssignments = await _apiClient.GetDepartmentAssignmentsAsync(
                    targetApiDepartment.Id, ct);
                var assignedIds = serviceAssignments
                    .Where(assignment => assignment.IsActive && assignment.OfficerId == officerId)
                    .Select(assignment => assignment.GrievanceId)
                    .ToHashSet();
                assignedGrievances = apiGrievances
                    .Where(grievance => assignedIds.Contains(grievance.Id))
                    .ToList();
            }

            var apiWards = await _apiClient.GetWardsAsync(ct);
            var apiCategories = await _apiClient.GetCategoriesAsync(ct);
            var allDepartmentGrievances = ApiGrievanceMapper.ToDomain(
                apiGrievances, apiWards, apiCategories, apiDepartments);
            var visibleGrievances = ApiGrievanceMapper.ToDomain(
                assignedGrievances, apiWards, apiCategories, apiDepartments);
            if (status.HasValue)
            {
                visibleGrievances = visibleGrievances
                    .Where(grievance => grievance.Status == status.Value).ToList();
            }

            var now = DateTime.UtcNow;
            var apiViewModel = new OfficerDashboardViewModel
            {
                DepartmentId = targetApiDepartment.Id,
                DepartmentName = targetApiDepartment.Name,
                Grievances = visibleGrievances,
                SelectedStatus = status,
                TotalCount = allDepartmentGrievances.Count,
                NewCount = allDepartmentGrievances.Count(grievance =>
                    grievance.Status == GrievanceStatus.Submitted),
                PendingCount = allDepartmentGrievances.Count(grievance =>
                    grievance.Status is GrievanceStatus.Submitted or GrievanceStatus.Assigned),
                AssignedCount = allDepartmentGrievances.Count(grievance =>
                    grievance.Status == GrievanceStatus.Assigned),
                InProgressCount = allDepartmentGrievances.Count(grievance =>
                    grievance.Status == GrievanceStatus.InProgress),
                ResolvedCount = allDepartmentGrievances.Count(grievance =>
                    grievance.Status == GrievanceStatus.Resolved),
                BreachedCount = allDepartmentGrievances.Count(grievance =>
                    grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected &&
                    grievance.DueAt < now)
            };
            ViewBag.Departments = apiDepartments.Select(department => new CivicVoice.Domain.Entities.Department
            {
                DepartmentId = department.Id,
                Name = department.Name,
                Email = department.Email
            }).ToList();
            return View(apiViewModel);
        }

        var isCommissioner = User.IsInRole("Commissioner");
        var assignments = isCommissioner
            ? []
            : (await _assignmentRepository.GetByOfficerIdAsync(
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty, ct)).ToArray();
        var assignedDepartments = assignments.Select(assignment => assignment.DepartmentId).Distinct().ToArray();
        var targetDeptId = departmentId ?? assignedDepartments.FirstOrDefault();
        if (!isCommissioner && (targetDeptId == 0 || !assignedDepartments.Contains(targetDeptId)))
        {
            return Forbid();
        }

        var dept = await _departmentService.GetByIdAsync(targetDeptId, ct);

        var allDepartmentCases = (await _grievanceService.GetGrievancesByDepartmentAsync(targetDeptId, ct)).ToList();
        var assignedGrievanceIds = assignments
            .Where(assignment => assignment.DepartmentId == targetDeptId)
            .Select(assignment => assignment.GrievanceId)
            .ToHashSet();
        var visibleCases = isCommissioner
            ? allDepartmentCases
            : allDepartmentCases.Where(grievance => assignedGrievanceIds.Contains(grievance.GrievanceId));
        if (status.HasValue)
        {
            visibleCases = visibleCases.Where(grievance => grievance.Status == status.Value);
        }

        var allDepts = await _departmentService.GetAllDepartmentsAsync(ct);
        ViewBag.Departments = isCommissioner
            ? allDepts
            : allDepts.Where(department => assignedDepartments.Contains(department.DepartmentId));

        var currentTime = DateTime.UtcNow;
        var vm = new OfficerDashboardViewModel
        {
            DepartmentId = targetDeptId,
            DepartmentName = dept?.Name ?? $"Department #{targetDeptId}",
            Grievances = visibleCases.ToList(),
            SelectedStatus = status,
            TotalCount = allDepartmentCases.Count,
            NewCount = allDepartmentCases.Count(grievance =>
                grievance.Status == GrievanceStatus.Submitted),
            PendingCount = allDepartmentCases.Count(grievance =>
                grievance.Status is GrievanceStatus.Submitted or GrievanceStatus.Assigned),
            AssignedCount = allDepartmentCases.Count(grievance =>
                grievance.Status == GrievanceStatus.Assigned),
            InProgressCount = allDepartmentCases.Count(grievance =>
                grievance.Status == GrievanceStatus.InProgress),
            ResolvedCount = allDepartmentCases.Count(grievance =>
                grievance.Status == GrievanceStatus.Resolved),
            BreachedCount = allDepartmentCases.Count(grievance =>
                grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected &&
                grievance.DueAt < currentTime)
        };

        return View(vm);
    }
}
