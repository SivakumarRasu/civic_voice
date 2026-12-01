using System.Security.Claims;
using System.Text;
using CivicVoice.Application.DTOs;
using CivicVoice.Application.Interfaces;
using CivicVoice.Domain.Enums;
using CivicVoice.Web.Services;
using CivicVoice.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CivicVoice.Web.Controllers;

public class GrievancesController : Controller
{
    private readonly IGrievanceService _grievanceService;
    private readonly ICategoryService _categoryService;
    private readonly IWardService _wardService;
    private readonly IDepartmentService _departmentService;
    private readonly IFeedbackService _feedbackService;
    private readonly IAssignmentRepository _assignmentRepository;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<GrievancesController> _logger;
    private readonly CivicVoiceApiClient _apiClient;
    private readonly bool _serviceApisEnabled;

    public GrievancesController(
        IGrievanceService grievanceService,
        ICategoryService categoryService,
        IWardService wardService,
        IDepartmentService departmentService,
        IFeedbackService feedbackService,
        IAssignmentRepository assignmentRepository,
        IWebHostEnvironment env,
        ILogger<GrievancesController> logger,
        CivicVoiceApiClient apiClient,
        IConfiguration configuration)
    {
        _grievanceService = grievanceService;
        _categoryService = categoryService;
        _wardService = wardService;
        _departmentService = departmentService;
        _feedbackService = feedbackService;
        _assignmentRepository = assignmentRepository;
        _env = env;
        _logger = logger;
        _apiClient = apiClient;
        _serviceApisEnabled = configuration.GetValue<bool>("ServiceApiIntegration:Enabled");
    }

    // ── Conventional & Session-Aware Listing ────────────────────────────────
    [Authorize(Roles = "Citizen,DepartmentOfficer,Commissioner")]
    public async Task<IActionResult> Index(
        string? searchTerm,
        GrievanceStatus? status,
        int? wardId,
        int? departmentId,
        bool overdueOnly,
        CancellationToken ct)
    {
        // Session: Store harmless ward preference (Phase 8)
        if (wardId.HasValue)
        {
            HttpContext.Session.SetInt32("PreferredWardId", wardId.Value);
        }
        else if (HttpContext.Session.GetInt32("PreferredWardId") is int savedWard)
        {
            wardId = savedWard;
        }

        var searchDto = new GrievanceSearchDto
        {
            SearchTerm = searchTerm,
            Status = status,
            WardId = wardId,
            DepartmentId = departmentId
        };
        var results = (await SearchVisibleGrievancesAsync(searchDto, ct)).ToList();
        if (overdueOnly)
        {
            results = results.Where(g => g.Status != GrievanceStatus.Resolved
                                      && g.Status != GrievanceStatus.Rejected
                                      && g.DueAt < DateTime.UtcNow).ToList();
        }

        var wards = await _wardService.GetAllWardsAsync(ct);
        var departments = await _departmentService.GetAllDepartmentsAsync(ct);

        var vm = new GrievanceListViewModel
        {
            Grievances = results,
            SearchTerm = searchTerm,
            Status = status,
            WardId = wardId,
            DepartmentId = departmentId,
            OverdueOnly = overdueOnly,
            Wards = wards.Select(w => new SelectListItem(w.Name, w.WardId.ToString(), w.WardId == wardId)).ToList(),
            Departments = departments.Select(d => new SelectListItem(d.Name, d.DepartmentId.ToString(), d.DepartmentId == departmentId)).ToList(),
            TotalCount = results.Count,
            OpenCount = results.Count(g => g.Status != GrievanceStatus.Resolved && g.Status != GrievanceStatus.Rejected),
            ResolvedCount = results.Count(g => g.Status == GrievanceStatus.Resolved),
            BreachedCount = results.Count(g => g.Status != GrievanceStatus.Resolved
                                               && g.Status != GrievanceStatus.Rejected
                                               && g.DueAt < DateTime.UtcNow)
        };

        return View(vm);
    }

    // ── Phase 9: Real AJAX Live Search Endpoint ─────────────────────────────
    [HttpGet]
    [Authorize(Roles = "Citizen,DepartmentOfficer,Commissioner")]
    public async Task<IActionResult> SearchAjax(
        string? searchTerm,
        GrievanceStatus? status,
        int? wardId,
        int? departmentId,
        bool overdueOnly,
        CancellationToken ct)
    {
        var searchDto = new GrievanceSearchDto
        {
            SearchTerm = searchTerm,
            Status = status,
            WardId = wardId,
            DepartmentId = departmentId
        };
        var results = await SearchVisibleGrievancesAsync(searchDto, ct);
        if (overdueOnly)
        {
            results = results.Where(g => g.Status != GrievanceStatus.Resolved 
                                      && g.Status != GrievanceStatus.Rejected 
                                      && g.DueAt < DateTime.UtcNow);
        }

        return PartialView("_GrievanceRows", results);
    }

    // ── Phase 8: Attribute Routing with Route Constraint ────────────────────
    [HttpGet("complaint/{id:int}")]
    [Authorize(Roles = "Citizen,DepartmentOfficer,Commissioner")]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var grievance = await _grievanceService.GetGrievanceByIdAsync(id, ct);
        if (grievance == null)
        {
            return NotFound($"Grievance #{id} does not exist.");
        }

        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var isOfficer = User.IsInRole("DepartmentOfficer");
        var isCommissioner = User.IsInRole("Commissioner");
        if (User.IsInRole("Citizen") && currentUserId != grievance.CitizenId)
        {
            return NotFound();
        }

        if (isOfficer &&
            !await _assignmentRepository.IsAssignedToOfficerAsync(id, currentUserId, ct))
        {
            return NotFound();
        }

        // Privacy rule: If anonymous, hide citizen ID unless commissioner or self
        if (grievance.IsAnonymous && currentUserId != grievance.CitizenId && !isCommissioner)
        {
            // Anonymous presentation
            ViewBag.DisplayCitizenName = "Anonymous Citizen";
        }
        else
        {
            ViewBag.DisplayCitizenName = grievance.CitizenId;
        }

        var existingFeedback = await _feedbackService.GetFeedbacksForGrievanceAsync(id, ct);
        var userFeedback = existingFeedback.FirstOrDefault(f => f.CitizenId == currentUserId);

        var vm = new GrievanceDetailsViewModel
        {
            Grievance = grievance,
            CanSubmitFeedback = grievance.Status == GrievanceStatus.Resolved 
                                && currentUserId == grievance.CitizenId 
                                && userFeedback == null,
            CanChangeStatus = isOfficer || isCommissioner,
            AllowedNextStatuses = GetAllowedNextStatuses(grievance.Status),
            ExistingFeedbacks = existingFeedback,
            HistoryTimeline = grievance.StatusHistories.OrderBy(h => h.ChangedAt).ToList()
        };

        return View(vm);
    }

    // ── Phase 5 / 7: Grievance Creation ─────────────────────────────────────
    [HttpGet]
    [Authorize(Roles = "Citizen")]
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        var vm = new CreateGrievanceViewModel();
        await PopulateDropdownsAsync(vm, ct);
        return View(vm);
    }

    [HttpPost]
    [Authorize(Roles = "Citizen")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateGrievanceViewModel vm, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            await PopulateDropdownsAsync(vm, ct);
            return View(vm);
        }

        if (_serviceApisEnabled)
        {
            try
            {
                var photograph = vm.Photo is { Length: > 0 }
                    ? await _apiClient.UploadPhotographAsync(vm.Photo, ct)
                    : null;
                var created = await _apiClient.CreateGrievanceAsync(
                    new ApiCreateGrievance(
                        vm.WardId, vm.CategoryId, vm.Description, vm.IsAnonymous, photograph), ct);
                TempData["SuccessMessage"] = $"Grievance #{created.Id} has been registered.";
                return RedirectToAction(nameof(ServiceDetails), new { id = created.Id });
            }
            catch (HttpRequestException exception)
            {
                _logger.LogWarning(exception, "Grievance API rejected or could not process a citizen submission.");
                ModelState.AddModelError(string.Empty,
                    "The grievance service could not process the request. Please review the form and try again.");
                await PopulateDropdownsAsync(vm, ct);
                return View(vm);
            }
        }

        var citizenId = User.FindFirstValue(ClaimTypes.NameIdentifier) 
            ?? User.Identity?.Name 
            ?? "anonymous_citizen";

        var dto = new CreateGrievanceDto
        {
            WardId = vm.WardId,
            CategoryId = vm.CategoryId,
            Description = vm.Description,
            Photo = vm.Photo,
            IsAnonymous = vm.IsAnonymous
        };

        // Handle secure photo upload
        if (vm.Photo != null && vm.Photo.Length > 0)
        {
            var uploadsFolder = Path.Combine(_env.WebRootPath, "uploads");
            if (!Directory.Exists(uploadsFolder))
            {
                Directory.CreateDirectory(uploadsFolder);
            }

            var extension = Path.GetExtension(vm.Photo.FileName).ToLowerInvariant();
            var uniqueFileName = $"{Guid.NewGuid():N}{extension}";
            var filePath = Path.Combine(uploadsFolder, uniqueFileName);

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await vm.Photo.CopyToAsync(stream, ct);
            }

            // Stored relative web path
            // Service will attach PhotoPath
        }

        var result = await _grievanceService.CreateGrievanceAsync(dto, citizenId, ct);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? "Failed to create grievance.");
            await PopulateDropdownsAsync(vm, ct);
            return View(vm);
        }

        TempData["SuccessMessage"] = $"Grievance #{result.Data!.GrievanceId} has been successfully registered and routed to the department.";
        return RedirectToAction(nameof(Details), new { id = result.Data.GrievanceId });
    }

    [HttpGet("service/{id:int}")]
    [Authorize(Roles = "Citizen,DepartmentOfficer,Commissioner")]
    public async Task<IActionResult> ServiceDetails(int id, CancellationToken ct)
    {
        if (!_serviceApisEnabled)
        {
            return NotFound();
        }

        var grievance = await _apiClient.GetGrievanceAsync(id, ct);
        if (grievance is null)
        {
            return NotFound();
        }

        return View(grievance);
    }

    // ── Status Transition ───────────────────────────────────────────────────
    [HttpPost]
    [Authorize(Roles = "DepartmentOfficer,Commissioner")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(int grievanceId, GrievanceStatus newStatus, CancellationToken ct)
    {
        var changedBy = User.Identity?.Name ?? User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "Officer";
        var officerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (User.IsInRole("DepartmentOfficer") &&
            (string.IsNullOrWhiteSpace(officerId) ||
             !await _assignmentRepository.IsAssignedToOfficerAsync(grievanceId, officerId, ct)))
        {
            return Forbid();
        }

        var result = await _grievanceService.UpdateStatusAsync(grievanceId, newStatus, changedBy, ct);
        if (!result.Success)
        {
            TempData["ErrorMessage"] = result.ErrorMessage;
        }
        else
        {
            TempData["SuccessMessage"] = $"Grievance #{grievanceId} status updated to {newStatus}.";
        }

        return RedirectToAction(nameof(Details), new { id = grievanceId });
    }

    // ── Phase 12: CSV Export with Security and CSV Escaping ─────────────────
    [HttpGet]
    [Authorize(Roles = "Citizen,DepartmentOfficer,Commissioner")]
    public async Task<IActionResult> ExportCsv(
        string? searchTerm,
        GrievanceStatus? status,
        int? wardId,
        int? departmentId,
        CancellationToken ct)
    {
        var searchDto = new GrievanceSearchDto
        {
            SearchTerm = searchTerm,
            Status = status,
            WardId = wardId,
            DepartmentId = departmentId
        };

        var grievances = await SearchVisibleGrievancesAsync(searchDto, ct);

        var sb = new StringBuilder();
        // CSV Header
        sb.AppendLine("GrievanceId,Ward,Category,Department,Status,CreatedAtUtc,DueAtUtc,IsSlaBreached,Description");

        foreach (var g in grievances)
        {
            var isBreached = g.Status != GrievanceStatus.Resolved 
                          && g.Status != GrievanceStatus.Rejected 
                          && g.DueAt < DateTime.UtcNow;

            var wardName = EscapeCsv(g.Ward?.Name ?? g.WardId.ToString());
            var catName = EscapeCsv(g.Category?.Name ?? g.CategoryId.ToString());
            var deptName = EscapeCsv(g.Category?.Department?.Name ?? "N/A");
            var desc = EscapeCsv(g.Description);

            sb.AppendLine($"{g.GrievanceId},{wardName},{catName},{deptName},{g.Status},{g.CreatedAt:u},{g.DueAt:u},{isBreached},{desc}");
        }

        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        var fileName = $"CivicVoice_Report_{DateTime.UtcNow:yyyyMMdd_HHmmss}.csv";

        return File(bytes, "text/csv", fileName);
    }

    private static string EscapeCsv(string value)
    {
        if (string.IsNullOrEmpty(value)) return "\"\"";
        // Double up existing quotes and enclose in quotes
        return $"\"{value.Replace("\"", "\"\"").Replace("\r\n", " ").Replace("\n", " ")}\"";
    }

    private async Task PopulateDropdownsAsync(CreateGrievanceViewModel vm, CancellationToken ct)
    {
        if (_serviceApisEnabled)
        {
            var serviceWards = await _apiClient.GetWardsAsync(ct);
            var serviceCategories = await _apiClient.GetCategoriesAsync(ct);
            vm.Wards = serviceWards.Select(w =>
                new SelectListItem($"{w.Name} ({w.Area})", w.Id.ToString())).ToList();
            vm.Categories = serviceCategories.Select(c =>
                new SelectListItem($"{c.Name} (SLA: {c.SlaHours}h)", c.Id.ToString())).ToList();
            return;
        }

        var wards = await _wardService.GetAllWardsAsync(ct);
        var categories = await _categoryService.GetAllWithDepartmentsAsync(ct);

        vm.Wards = wards.Select(w => new SelectListItem($"{w.Name} ({w.Area})", w.WardId.ToString())).ToList();
        vm.Categories = categories.Select(c => new SelectListItem($"{c.Name} (Dept: {c.Department?.Name ?? "General"}, SLA: {c.DefaultSlaHours}h)", c.CategoryId.ToString())).ToList();
    }

    private async Task<IEnumerable<CivicVoice.Domain.Entities.Grievance>> SearchVisibleGrievancesAsync(
        GrievanceSearchDto searchDto, CancellationToken ct)
    {
        if (User.IsInRole("Commissioner"))
        {
            return await _grievanceService.SearchGrievancesAsync(searchDto, ct);
        }

        if (User.IsInRole("DepartmentOfficer"))
        {
            var officerId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
            var assignments = await _assignmentRepository.GetByOfficerIdAsync(officerId, ct);
            var grievanceIds = assignments.Select(assignment => assignment.GrievanceId).ToHashSet();
            return (await _grievanceService.SearchGrievancesAsync(searchDto, ct))
                .Where(grievance => grievanceIds.Contains(grievance.GrievanceId));
        }

        searchDto.CitizenId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return await _grievanceService.SearchGrievancesAsync(searchDto, ct);
    }

    private static List<GrievanceStatus> GetAllowedNextStatuses(GrievanceStatus current)
    {
        return current switch
        {
            GrievanceStatus.Submitted => new() { GrievanceStatus.Assigned, GrievanceStatus.Rejected },
            GrievanceStatus.Assigned => new() { GrievanceStatus.InProgress, GrievanceStatus.Rejected },
            GrievanceStatus.InProgress => new() { GrievanceStatus.Resolved, GrievanceStatus.Rejected },
            _ => new()
        };
    }
}
