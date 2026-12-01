using CivicVoice.Application.Interfaces;
using System.Security.Claims;
using CivicVoice.Domain.Enums;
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

    public OfficerController(
        IGrievanceService grievanceService,
        IDepartmentService departmentService,
        IAssignmentRepository assignmentRepository)
    {
        _grievanceService = grievanceService;
        _departmentService = departmentService;
        _assignmentRepository = assignmentRepository;
    }

    public async Task<IActionResult> Dashboard(int? departmentId, GrievanceStatus? status, CancellationToken ct)
    {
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

        var grievances = await _grievanceService.GetGrievancesByDepartmentAsync(targetDeptId, ct);
        if (!isCommissioner)
        {
            var assignedGrievanceIds = assignments
                .Where(assignment => assignment.DepartmentId == targetDeptId)
                .Select(assignment => assignment.GrievanceId)
                .ToHashSet();
            grievances = grievances.Where(grievance => assignedGrievanceIds.Contains(grievance.GrievanceId));
        }
        if (status.HasValue)
        {
            grievances = grievances.Where(g => g.Status == status.Value);
        }

        var list = grievances.ToList();

        var vm = new OfficerDashboardViewModel
        {
            DepartmentId = targetDeptId,
            DepartmentName = dept?.Name ?? $"Department #{targetDeptId}",
            Grievances = list,
            SelectedStatus = status,
            AssignedCount = list.Count(g => g.Status == GrievanceStatus.Assigned),
            InProgressCount = list.Count(g => g.Status == GrievanceStatus.InProgress),
            ResolvedCount = list.Count(g => g.Status == GrievanceStatus.Resolved),
            BreachedCount = list.Count(g => g.Status != GrievanceStatus.Resolved 
                                         && g.Status != GrievanceStatus.Rejected 
                                         && g.DueAt < DateTime.UtcNow)
        };

        var allDepts = await _departmentService.GetAllDepartmentsAsync(ct);
        ViewBag.Departments = isCommissioner
            ? allDepts
            : allDepts.Where(department => assignedDepartments.Contains(department.DepartmentId));

        return View(vm);
    }
}
