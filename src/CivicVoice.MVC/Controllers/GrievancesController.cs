using System.Security.Claims;
using System.Text;
using CivicVoice.Application.DTOs;
using CivicVoice.Application.Interfaces;
using CivicVoice.Domain.Entities;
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
    [HttpGet("/citizen/cases")]
    [HttpGet("/commissioner/cases")]
    [HttpGet("/officer/cases")]
    public async Task<IActionResult> Index(
        string? searchTerm,
        GrievanceStatus? status,
        int? wardId,
        int? departmentId,
        bool overdueOnly,
        int? categoryId,
        DateTime? fromDate,
        DateTime? toDate,
        string? slaStatus,
        string? sortBy,
        bool? sortDescending,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        var currentPage = page ?? 1;
        var currentPageSize = pageSize ?? 20;
        var normalizedSort = string.IsNullOrWhiteSpace(sortBy) ? "created" : sortBy.Trim().ToLowerInvariant();
        var normalizedSlaStatus = overdueOnly ? "breached" : slaStatus?.Trim().ToLowerInvariant();
        if (currentPage < 1 || currentPageSize is < 1 or > 100 ||
            normalizedSort is not ("created" or "deadline") ||
            normalizedSlaStatus is not (null or "breached" or "on-track") ||
            fromDate.HasValue && toDate.HasValue && fromDate.Value.Date > toDate.Value.Date)
        {
            return BadRequest("One or more grievance list filters are invalid.");
        }

        IReadOnlyList<ApiDepartment>? apiOfficerDepartments = null;
        HashSet<int>? legacyOfficerDepartmentIds = null;
        if (User.IsInRole("DepartmentOfficer"))
        {
            if (_serviceApisEnabled)
            {
                apiOfficerDepartments = await _apiClient.GetMyDepartmentsAsync(ct);
                if (departmentId.HasValue &&
                    !apiOfficerDepartments.Any(department => department.Id == departmentId.Value))
                {
                    return Forbid();
                }
            }
            else
            {
                legacyOfficerDepartmentIds = (await _assignmentRepository.GetByOfficerIdAsync(
                    User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty, ct))
                    .Select(assignment => assignment.DepartmentId)
                    .ToHashSet();
                if (departmentId.HasValue && !legacyOfficerDepartmentIds.Contains(departmentId.Value))
                {
                    return Forbid();
                }
            }
        }

        // Session: Store harmless ward preference (Phase 8)
        if (wardId.HasValue)
        {
            HttpContext.Session.SetInt32("PreferredWardId", wardId.Value);
        }
        else if (HttpContext.Session.GetInt32("PreferredWardId") is int savedWard)
        {
            wardId = savedWard;
        }

        DateTime? fromUtc = fromDate.HasValue
            ? DateTime.SpecifyKind(fromDate.Value.Date, DateTimeKind.Utc)
            : null;
        DateTime? toUtc = toDate.HasValue
            ? DateTime.SpecifyKind(toDate.Value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc)
            : null;
        var search = new ApiGrievanceSearch(
            SearchTerm: searchTerm,
            Status: status,
            WardId: wardId,
            CategoryId: categoryId,
            DepartmentId: departmentId,
            FromUtc: fromUtc,
            ToUtc: toUtc,
            SortBy: normalizedSort,
            SortDescending: sortDescending ?? true,
            SlaStatus: normalizedSlaStatus);

        IReadOnlyList<Grievance> pageResults;
        int totalCount;
        int totalPages;
        IReadOnlyList<ApiWard>? serviceWards = null;
        IReadOnlyList<ApiCategory>? serviceCategories = null;
        IReadOnlyList<ApiDepartment>? serviceDepartments = null;

        if (_serviceApisEnabled && !User.IsInRole("DepartmentOfficer"))
        {
            var apiPage = User.IsInRole("Commissioner")
                ? await _apiClient.GetGrievancesPageAsync(search, currentPage, currentPageSize, ct)
                : await _apiClient.GetMyGrievancesPageAsync(search, currentPage, currentPageSize, ct);
            serviceWards = await _apiClient.GetWardsAsync(ct);
            serviceCategories = await _apiClient.GetCategoriesAsync(ct);
            serviceDepartments = await _apiClient.GetDepartmentsAsync(ct);
            pageResults = ApiGrievanceMapper.ToDomain(
                apiPage.Items, serviceWards, serviceCategories, serviceDepartments);
            totalCount = apiPage.TotalCount;
            totalPages = Math.Max(1, apiPage.TotalPages);
        }
        else
        {
            var searchDto = new GrievanceSearchDto
            {
                SearchTerm = searchTerm,
                Status = status,
                WardId = wardId,
                DepartmentId = departmentId
            };
            var results = (await SearchVisibleGrievancesAsync(searchDto, ct)).ToList();
            if (categoryId.HasValue)
            {
                results = results.Where(grievance => grievance.CategoryId == categoryId.Value).ToList();
            }

            if (fromUtc.HasValue)
            {
                results = results.Where(grievance => grievance.CreatedAt >= fromUtc.Value).ToList();
            }

            if (toUtc.HasValue)
            {
                results = results.Where(grievance => grievance.CreatedAt <= toUtc.Value).ToList();
            }

            if (normalizedSlaStatus == "breached")
            {
                results = results.Where(grievance =>
                    grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected &&
                    grievance.DueAt < DateTime.UtcNow).ToList();
            }
            else if (normalizedSlaStatus == "on-track")
            {
                results = results.Where(grievance =>
                    grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected &&
                    grievance.DueAt >= DateTime.UtcNow).ToList();
            }

            results = normalizedSort == "deadline"
                ? (sortDescending ?? true
                    ? results.OrderByDescending(grievance => grievance.DueAt).ToList()
                    : results.OrderBy(grievance => grievance.DueAt).ToList())
                : (sortDescending ?? true
                    ? results.OrderByDescending(grievance => grievance.CreatedAt).ToList()
                    : results.OrderBy(grievance => grievance.CreatedAt).ToList());
            totalCount = results.Count;
            totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)currentPageSize));
            pageResults = results.Skip((currentPage - 1) * currentPageSize)
                .Take(currentPageSize).ToList();
        }

        var wards = _serviceApisEnabled
            ? (serviceWards ?? await _apiClient.GetWardsAsync(ct)).Select(ward =>
                new SelectListItem(ward.Name, ward.Id.ToString(), ward.Id == wardId)).ToList()
            : (await _wardService.GetAllWardsAsync(ct)).Select(ward =>
                new SelectListItem(ward.Name, ward.WardId.ToString(), ward.WardId == wardId)).ToList();
        var departments = _serviceApisEnabled
            ? (apiOfficerDepartments ?? serviceDepartments ?? await _apiClient.GetDepartmentsAsync(ct)).Select(department =>
                new SelectListItem(department.Name, department.Id.ToString(), department.Id == departmentId)).ToList()
            : (await GetLegacyDepartmentsForCurrentUserAsync(legacyOfficerDepartmentIds, ct)).Select(department =>
                new SelectListItem(department.Name, department.DepartmentId.ToString(), department.DepartmentId == departmentId)).ToList();
        var categories = _serviceApisEnabled
            ? (serviceCategories ?? await _apiClient.GetCategoriesAsync(ct)).Select(category =>
                new SelectListItem(category.Name, category.Id.ToString(), category.Id == categoryId)).ToList()
            : (await _categoryService.GetAllWithDepartmentsAsync(ct)).Select(category =>
                new SelectListItem(category.Name, category.CategoryId.ToString(), category.CategoryId == categoryId)).ToList();

        var vm = new GrievanceListViewModel
        {
            Grievances = pageResults,
            SearchTerm = searchTerm,
            Status = status,
            WardId = wardId,
            DepartmentId = departmentId,
            CategoryId = categoryId,
            OverdueOnly = normalizedSlaStatus == "breached",
            SlaStatus = normalizedSlaStatus,
            SortBy = normalizedSort,
            SortDescending = sortDescending ?? true,
            FromDate = fromDate,
            ToDate = toDate,
            Page = currentPage,
            PageSize = currentPageSize,
            TotalPages = totalPages,
            Wards = wards,
            Departments = departments,
            Categories = categories,
            TotalCount = totalCount,
            OpenCount = pageResults.Count(grievance =>
                grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected),
            ResolvedCount = pageResults.Count(grievance => grievance.Status == GrievanceStatus.Resolved),
            BreachedCount = pageResults.Count(grievance =>
                grievance.Status is not GrievanceStatus.Resolved and not GrievanceStatus.Rejected &&
                grievance.DueAt < DateTime.UtcNow)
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
        if (_serviceApisEnabled)
        {
            var serviceViewModel = await BuildServiceDetailsAsync(id, ct);
            return serviceViewModel is null ? NotFound() : View(serviceViewModel);
        }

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

    [HttpGet("/complaint/{id:int}/attachments/{attachmentId:long}")]
    [Authorize(Roles = "Citizen,DepartmentOfficer,Commissioner")]
    public async Task<IActionResult> Attachment(
        int id, long attachmentId, bool download = false, CancellationToken ct = default)
    {
        if (!_serviceApisEnabled)
        {
            return NotFound();
        }

        var attachment = await _apiClient.GetAttachmentContentAsync(id, attachmentId, download, ct);
        if (attachment is null)
        {
            return NotFound();
        }

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return download && !string.IsNullOrWhiteSpace(attachment.FileName)
            ? File(attachment.Bytes, attachment.ContentType, attachment.FileName)
            : File(attachment.Bytes, attachment.ContentType);
    }

    // ── Phase 5 / 7: Grievance Creation ─────────────────────────────────────
    [HttpGet("/Grievances/Create")]
    [HttpGet("/citizen/report")]
    [Authorize(Roles = "Citizen")]
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        var vm = new CreateGrievanceViewModel();
        await PopulateDropdownsAsync(vm, ct);
        return View(vm);
    }

    [HttpPost("/Grievances/Create")]
    [HttpPost("/citizen/report")]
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
                return RedirectToAction(nameof(Details), new { id = created.Id });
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

        return RedirectToAction(nameof(Details), new { id });
    }

    // ── Status Transition ───────────────────────────────────────────────────
    [HttpPost]
    [Authorize(Roles = "DepartmentOfficer,Commissioner")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(int grievanceId, GrievanceStatus newStatus, CancellationToken ct)
    {
        if (_serviceApisEnabled)
        {
            var grievance = await _apiClient.GetGrievanceAsync(grievanceId, ct);
            if (grievance is null)
            {
                return NotFound();
            }

            try
            {
                await _apiClient.UpdateGrievanceStatusAsync(
                    grievanceId, newStatus, grievance.RowVersion, ct);
                TempData["SuccessMessage"] = $"Grievance #{grievanceId} status updated to {newStatus}.";
            }
            catch (HttpRequestException exception) when (
                exception.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Forbidden)
            {
                return exception.StatusCode == System.Net.HttpStatusCode.NotFound ? NotFound() : Forbid();
            }
            catch (HttpRequestException exception)
            {
                _logger.LogWarning(exception,
                    "Grievance API rejected status update for grievance {GrievanceId}.", grievanceId);
                TempData["ErrorMessage"] =
                    "The status was not changed. The case may have changed since you opened it; reload and try again.";
            }

            return RedirectToAction(nameof(Details), new { id = grievanceId });
        }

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

    private async Task<IEnumerable<Department>> GetLegacyDepartmentsForCurrentUserAsync(
        HashSet<int>? officerDepartmentIds, CancellationToken ct)
    {
        var departments = await _departmentService.GetAllDepartmentsAsync(ct);
        return officerDepartmentIds is null
            ? departments
            : departments.Where(department => officerDepartmentIds.Contains(department.DepartmentId));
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

    private async Task<GrievanceDetailsViewModel?> BuildServiceDetailsAsync(int id, CancellationToken ct)
    {
        var apiGrievance = await _apiClient.GetGrievanceAsync(id, ct);
        if (apiGrievance is null)
        {
            return null;
        }

        var wards = await _apiClient.GetWardsAsync(ct);
        var categories = await _apiClient.GetCategoriesAsync(ct);
        var departments = await _apiClient.GetDepartmentsAsync(ct);
        var grievance = ApiGrievanceMapper.ToDomain(
            [apiGrievance], wards, categories, departments).Single();

        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var isCommissioner = User.IsInRole("Commissioner");
        var isStaff = isCommissioner || User.IsInRole("DepartmentOfficer");
        ViewBag.DisplayCitizenName = grievance.IsAnonymous && currentUserId != grievance.CitizenId && !isCommissioner
            ? "Anonymous Citizen"
            : grievance.CitizenId;
        ViewBag.IsServiceApiMode = true;

        var apiFeedback = await _apiClient.GetFeedbackAsync(id, ct);
        var userFeedback = apiFeedback.FirstOrDefault(feedback => feedback.CitizenId == currentUserId);
        var history = isStaff
            ? (await _apiClient.GetStatusHistoryAsync(id, ct))
                .OrderBy(item => item.ChangedAtUtc)
                .Select(item => new StatusHistory
                {
                    GrievanceId = id,
                    OldStatus = item.OldStatus.HasValue ? (GrievanceStatus)item.OldStatus.Value : null,
                    NewStatus = (GrievanceStatus)item.NewStatus,
                    ChangedAt = item.ChangedAtUtc,
                    ChangedBy = item.ChangedBy
                })
                .ToList()
            : [];
        if (history.Count == 0)
        {
            history.Add(new StatusHistory
            {
                GrievanceId = id,
                NewStatus = GrievanceStatus.Submitted,
                ChangedAt = grievance.CreatedAt,
                ChangedBy = "System"
            });
        }

        return new GrievanceDetailsViewModel
        {
            Grievance = grievance,
            Attachments = apiGrievance.Attachments.Select(attachment =>
                new GrievanceAttachmentViewModel(
                    attachment.Id,
                    attachment.FileName,
                    attachment.ContentType,
                    attachment.SizeBytes,
                    attachment.CreatedAtUtc)).ToList(),
            CanSubmitFeedback = User.IsInRole("Citizen") &&
                grievance.Status == GrievanceStatus.Resolved &&
                currentUserId == grievance.CitizenId &&
                userFeedback is null,
            CanChangeStatus = isStaff,
            AllowedNextStatuses = GetAllowedNextStatuses(grievance.Status),
            ExistingFeedbacks = apiFeedback.Select(feedback => new Feedback
            {
                FeedbackId = checked((int)feedback.Id),
                GrievanceId = feedback.GrievanceId,
                CitizenId = feedback.CitizenId,
                Rating = feedback.Rating,
                Comments = feedback.Comments,
                CreatedAt = feedback.CreatedAtUtc
            }).ToList(),
            HistoryTimeline = history
        };
    }

    private async Task<IEnumerable<CivicVoice.Domain.Entities.Grievance>> SearchVisibleGrievancesAsync(
        GrievanceSearchDto searchDto, CancellationToken ct)
    {
        if (_serviceApisEnabled)
        {
            var search = new ApiGrievanceSearch(
                SearchTerm: searchDto.SearchTerm,
                Status: searchDto.Status,
                WardId: searchDto.WardId,
                CategoryId: searchDto.CategoryId,
                DepartmentId: searchDto.DepartmentId);
            IReadOnlyList<ApiGrievance> apiGrievances;

            if (User.IsInRole("Commissioner"))
            {
                apiGrievances = await _apiClient.GetGrievancesAsync(search, ct);
            }
            else if (User.IsInRole("DepartmentOfficer"))
            {
                var officerId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
                var departments = await _apiClient.GetMyDepartmentsAsync(ct);
                var requestedDepartments = searchDto.DepartmentId is int selectedDepartment
                    ? departments.Where(department => department.Id == selectedDepartment)
                    : departments;
                var visibleGrievances = new Dictionary<int, ApiGrievance>();

                foreach (var department in requestedDepartments)
                {
                    var departmentGrievances = await _apiClient.GetDepartmentGrievancesAsync(
                        department.Id, search, ct);
                    var assignments = await _apiClient.GetDepartmentAssignmentsAsync(department.Id, ct);
                    var assignedIds = assignments
                        .Where(assignment => assignment.IsActive && assignment.OfficerId == officerId)
                        .Select(assignment => assignment.GrievanceId)
                        .ToHashSet();
                    foreach (var grievance in departmentGrievances.Where(
                                 grievance => assignedIds.Contains(grievance.Id)))
                    {
                        visibleGrievances[grievance.Id] = grievance;
                    }
                }

                apiGrievances = visibleGrievances.Values.ToList();
            }
            else if (User.IsInRole("Citizen"))
            {
                apiGrievances = await _apiClient.GetMyGrievancesAsync(search, ct);
            }
            else
            {
                return Array.Empty<CivicVoice.Domain.Entities.Grievance>();
            }

            var wards = await _apiClient.GetWardsAsync(ct);
            var categories = await _apiClient.GetCategoriesAsync(ct);
            var departmentsForMapping = await _apiClient.GetDepartmentsAsync(ct);
            return ApiGrievanceMapper.ToDomain(apiGrievances, wards, categories, departmentsForMapping);
        }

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
