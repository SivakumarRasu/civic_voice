using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using CivicVoice.Domain.Enums;

namespace CivicVoice.Web.Services;

public sealed class CivicVoiceApiClient(HttpClient httpClient)
{
    public async Task<IReadOnlyList<ApiCategory>> GetCategoriesAsync(CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<IReadOnlyList<ApiCategory>>(
            "api/v1/categories", ct) ?? throw new InvalidOperationException("Category API returned an empty response.");

    public async Task<IReadOnlyList<ApiWard>> GetWardsAsync(CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<IReadOnlyList<ApiWard>>(
            "api/v1/wards", ct) ?? throw new InvalidOperationException("Ward API returned an empty response.");

    public async Task<IReadOnlyList<ApiDepartment>> GetDepartmentsAsync(CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<IReadOnlyList<ApiDepartment>>(
            "api/v1/departments", ct) ?? throw new InvalidOperationException("Department API returned an empty response.");

    public async Task<IReadOnlyList<ApiDepartment>> GetMyDepartmentsAsync(CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<IReadOnlyList<ApiDepartment>>(
            "api/v1/departments/mine", ct) ?? throw new InvalidOperationException("Department API returned an empty response.");

    public Task<IReadOnlyList<ApiGrievance>> GetGrievancesAsync(
        ApiGrievanceSearch search, CancellationToken ct) =>
        GetAllPagesAsync<ApiGrievance>(
            page => BuildGrievancePath("api/v1/grievances", search, page), ct);

    public Task<IReadOnlyList<ApiGrievance>> GetMyGrievancesAsync(
        ApiGrievanceSearch search, CancellationToken ct) =>
        GetAllPagesAsync<ApiGrievance>(
            page => BuildGrievancePath("api/v1/grievances/my", search, page), ct);

    public Task<IReadOnlyList<ApiGrievance>> GetDepartmentGrievancesAsync(
        int departmentId, ApiGrievanceSearch search, CancellationToken ct) =>
        GetAllPagesAsync<ApiGrievance>(
            page => BuildGrievancePath($"api/v1/grievances/department/{departmentId}", search, page), ct);

    public Task<ApiPagedResponse<ApiGrievance>> GetGrievancesPageAsync(
        ApiGrievanceSearch search, int page, int pageSize, CancellationToken ct) =>
        GetPageAsync<ApiGrievance>(
            BuildGrievancePath("api/v1/grievances", search, page, pageSize), ct);

    public Task<ApiPagedResponse<ApiGrievance>> GetMyGrievancesPageAsync(
        ApiGrievanceSearch search, int page, int pageSize, CancellationToken ct) =>
        GetPageAsync<ApiGrievance>(
            BuildGrievancePath("api/v1/grievances/my", search, page, pageSize), ct);

    public Task<ApiPagedResponse<ApiGrievance>> GetDepartmentGrievancesPageAsync(
        int departmentId, ApiGrievanceSearch search, int page, int pageSize, CancellationToken ct) =>
        GetPageAsync<ApiGrievance>(
            BuildGrievancePath($"api/v1/grievances/department/{departmentId}", search, page, pageSize), ct);

    public Task<IReadOnlyList<ApiPublicGrievance>> GetPublicGrievancesAsync(CancellationToken ct) =>
        GetAllPagesAsync<ApiPublicGrievance>(
            page => $"api/v1/grievances/public?page={page}&pageSize=100", ct);

    public async Task<IReadOnlyList<ApiAssignment>> GetDepartmentAssignmentsAsync(
        int departmentId, CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<IReadOnlyList<ApiAssignment>>(
            $"api/v1/assignments/department/{departmentId}", ct)
        ?? throw new InvalidOperationException("Assignment API returned an empty response.");

    public async Task<IReadOnlyList<ApiStatusHistory>> GetStatusHistoryAsync(
        int grievanceId, CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<IReadOnlyList<ApiStatusHistory>>(
            $"api/v1/status/{grievanceId}/history", ct)
        ?? throw new InvalidOperationException("Status API returned an empty response.");

    public async Task<IReadOnlyList<ApiFeedback>> GetFeedbackAsync(int grievanceId, CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<IReadOnlyList<ApiFeedback>>(
            $"api/v1/grievances/{grievanceId}/feedback", ct)
        ?? throw new InvalidOperationException("Feedback API returned an empty response.");

    public async Task<ApiSlaAnalytics> GetSlaAnalyticsAsync(
        DateTime? fromUtc,
        DateTime? toUtc,
        int? departmentId,
        int? categoryId,
        GrievanceStatus? status,
        CancellationToken ct)
    {
        var query = new List<string>();
        if (fromUtc.HasValue)
        {
            query.Add($"fromUtc={Uri.EscapeDataString(fromUtc.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture))}");
        }

        if (toUtc.HasValue)
        {
            query.Add($"toUtc={Uri.EscapeDataString(toUtc.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture))}");
        }

        if (departmentId.HasValue)
        {
            query.Add($"departmentId={departmentId.Value}");
        }

        if (categoryId.HasValue)
        {
            query.Add($"categoryId={categoryId.Value}");
        }

        if (status.HasValue)
        {
            query.Add($"status={(int)status.Value}");
        }

        var path = "api/v1/sla/analytics";
        if (query.Count > 0)
        {
            path += "?" + string.Join("&", query);
        }

        var response = await httpClient.GetFromJsonAsync<ApiSlaAnalyticsResponse>(path, ct)
            ?? throw new InvalidOperationException("SLA analytics API returned an empty response.");

        return new ApiSlaAnalytics(
            response.TotalTracked,
            response.ActiveCases,
            response.ApproachingDeadline,
            response.BreachedCases,
            response.ResolvedCases,
            response.ResolvedOnTime,
            response.CompliancePercentage,
            response.AverageResolutionHours,
            response.Departments.Select(item => new ApiSlaDepartmentMetric(
                item.DepartmentId,
                $"Department #{item.DepartmentId}",
                item.TotalTracked,
                item.Open,
                item.Resolved,
                item.Breached)).ToList(),
            response.Trends,
            response.RecentEscalations,
            response.Breaches);
    }

    public async Task<ApiFeedback> SubmitFeedbackAsync(
        int grievanceId, int rating, string? comments, CancellationToken ct)
    {
        using var response = await httpClient.PostAsJsonAsync(
            $"api/v1/grievances/{grievanceId}/feedback",
            new ApiSubmitFeedback(rating, comments), ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<ApiFeedback>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Feedback API returned an empty response.");
    }

    public async Task<ApiGrievance> CreateGrievanceAsync(ApiCreateGrievance request, CancellationToken ct)
    {
        using var response = await httpClient.PostAsJsonAsync("api/v1/grievances", request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<ApiGrievance>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Grievance API returned an empty response.");
    }

    public async Task<ApiGrievance> UpdateGrievanceStatusAsync(
        int id, GrievanceStatus status, string rowVersion, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"api/v1/grievances/{id}/status")
        {
            Content = JsonContent.Create(new ApiUpdateGrievanceStatus((int)status))
        };
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{rowVersion}\"");
        using var response = await httpClient.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<ApiGrievance>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Grievance API returned an empty response.");
    }

    public async Task<ApiPhotograph> UploadPhotographAsync(IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        using var content = new MultipartFormDataContent();
        var fileContent = new StreamContent(stream);
        if (!MediaTypeHeaderValue.TryParse(file.ContentType, out var mediaType))
        {
            throw new InvalidOperationException("The selected photograph has an invalid content type.");
        }

        fileContent.Headers.ContentType = mediaType;
        content.Add(fileContent, "file", Path.GetFileName(file.FileName));
        using var response = await httpClient.PostAsync("api/v1/grievances/attachments", content, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<ApiPhotograph>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Photo storage API returned an empty response.");
    }

    public async Task<ApiGrievance?> GetGrievanceAsync(int id, CancellationToken ct)
    {
        using var response = await httpClient.GetAsync($"api/v1/grievances/{id}", ct);
        if (response.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Forbidden)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<ApiGrievance>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Grievance API returned an empty response.");
    }

    public async Task<ApiAttachmentContent?> GetAttachmentContentAsync(
        int grievanceId, long attachmentId, bool download, CancellationToken ct)
    {
        var path = $"api/v1/grievances/{grievanceId}/attachments/{attachmentId}?download={download.ToString().ToLowerInvariant()}";
        using var response = await httpClient.GetAsync(path, ct);
        if (response.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Forbidden)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var contentType = response.Content.Headers.ContentType?.MediaType
            ?? throw new InvalidDataException("Attachment API response did not include a content type.");
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
            ?? response.Content.Headers.ContentDisposition?.FileName;
        return new ApiAttachmentContent(
            bytes,
            contentType,
            fileName is null ? null : Path.GetFileName(fileName.Trim('"')));
    }

    private async Task<IReadOnlyList<T>> GetAllPagesAsync<T>(
        Func<int, string> pathForPage, CancellationToken ct)
    {
        var items = new List<T>();
        var pageNumber = 1;
        int? totalPages = null;
        while (!totalPages.HasValue || pageNumber <= totalPages.Value)
        {
            var page = await httpClient.GetFromJsonAsync<ApiPagedResponse<T>>(
                pathForPage(pageNumber), ct)
                ?? throw new InvalidOperationException("Grievance API returned an empty response.");
            items.AddRange(page.Items);
            totalPages ??= page.TotalPages;
            pageNumber++;
        }

        return items;
    }

    private async Task<ApiPagedResponse<T>> GetPageAsync<T>(string path, CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<ApiPagedResponse<T>>(path, ct)
        ?? throw new InvalidOperationException("Grievance API returned an empty page response.");

    private static string BuildGrievancePath(
        string path, ApiGrievanceSearch search, int page, int pageSize = 100)
    {
        var query = new StringBuilder($"?page={page}&pageSize={pageSize}");
        if (!string.IsNullOrWhiteSpace(search.SearchTerm))
        {
            query.Append("&search=").Append(Uri.EscapeDataString(search.SearchTerm));
        }

        if (search.Status.HasValue)
        {
            query.Append("&status=").Append((int)search.Status.Value);
        }

        if (search.WardId.HasValue)
        {
            query.Append("&wardId=").Append(search.WardId.Value);
        }

        if (search.CategoryId.HasValue)
        {
            query.Append("&categoryId=").Append(search.CategoryId.Value);
        }

        if (search.DepartmentId.HasValue)
        {
            query.Append("&departmentId=").Append(search.DepartmentId.Value);
        }

        if (search.FromUtc.HasValue)
        {
            query.Append("&fromUtc=").Append(Uri.EscapeDataString(
                search.FromUtc.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)));
        }

        if (search.ToUtc.HasValue)
        {
            query.Append("&toUtc=").Append(Uri.EscapeDataString(
                search.ToUtc.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)));
        }

        if (search.OverdueOnly)
        {
            query.Append("&overdueOnly=true");
        }

        if (!string.IsNullOrWhiteSpace(search.SlaStatus))
        {
            query.Append("&slaStatus=").Append(Uri.EscapeDataString(search.SlaStatus));
        }

        if (!string.IsNullOrWhiteSpace(search.SortBy))
        {
            query.Append("&sortBy=").Append(Uri.EscapeDataString(search.SortBy));
            query.Append("&sortDescending=").Append(search.SortDescending.ToString().ToLowerInvariant());
        }

        return path + query;
    }
}

public sealed record ApiCategory(int Id, string Name, string? Description, int SlaHours, int DepartmentId);
public sealed record ApiWard(int Id, string Name, string? Area, string? Pincode);
public sealed record ApiDepartment(int Id, string Name, string Email, bool IsActive);
public sealed record ApiGrievanceSearch(
    string? SearchTerm = null,
    GrievanceStatus? Status = null,
    int? WardId = null,
    int? CategoryId = null,
    int? DepartmentId = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    bool OverdueOnly = false,
    string? SortBy = null,
    bool SortDescending = true,
    string? SlaStatus = null);
public sealed record ApiCreateGrievance(
    int WardId, int CategoryId, string Description, bool IsAnonymous, ApiPhotograph? Photograph = null);
public sealed record ApiUpdateGrievanceStatus(int Status);
public sealed record ApiPhotograph(string FileName, string ContentType, long SizeBytes, string StorageKey);
public sealed record ApiGrievance(
    int Id,
    string CitizenId,
    int WardId,
    int CategoryId,
    int DepartmentId,
    string Description,
    bool IsAnonymous,
    int Status,
    DateTime CreatedAtUtc,
    DateTime DueAtUtc,
    string RowVersion,
    IReadOnlyList<ApiAttachment> Attachments);
public sealed record ApiPublicGrievance(
    int Id, int WardId, int CategoryId, int DepartmentId, string Description,
    bool IsAnonymous, int Status, DateTime CreatedAtUtc, DateTime DueAtUtc);
public sealed record ApiPagedResponse<T>(
    IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, int TotalPages);
public sealed record ApiAssignment(
    long Id, Guid EventId, int GrievanceId, int DepartmentId, string? OfficerId,
    bool IsActive, DateTime AssignedAtUtc);
public sealed record ApiStatusHistory(
    Guid EventId, int GrievanceId, int DepartmentId, int CategoryId,
    int? OldStatus, int NewStatus, string ChangedBy, DateTime ChangedAtUtc);
public sealed record ApiFeedback(
    long Id, int GrievanceId, string CitizenId, int Rating, string? Comments, DateTime CreatedAtUtc);
public sealed record ApiSubmitFeedback(int Rating, string? Comments);
public sealed record ApiAttachment(long Id, string FileName, string ContentType, long SizeBytes, string StorageKey, DateTime CreatedAtUtc);
public sealed record ApiAttachmentContent(byte[] Bytes, string ContentType, string? FileName);
public sealed record ApiSlaAnalyticsResponse(
    int TotalTracked,
    int ActiveCases,
    int ApproachingDeadline,
    int BreachedCases,
    int ResolvedCases,
    int ResolvedOnTime,
    double? CompliancePercentage,
    double? AverageResolutionHours,
    IReadOnlyList<ApiSlaDepartmentMetricResponse> Departments,
    IReadOnlyList<ApiSlaTrendPoint> Trends,
    IReadOnlyList<ApiSlaEscalation> RecentEscalations,
    IReadOnlyList<ApiSlaBreach> Breaches);
public sealed record ApiSlaDepartmentMetricResponse(
    int DepartmentId, int TotalTracked, int Open, int Resolved, int Breached);
public sealed record ApiSlaDepartmentMetric(
    int DepartmentId, string DepartmentName, int TotalTracked, int Open, int Resolved, int Breached);
public sealed record ApiSlaTrendPoint(int Year, int Month, int Created, int Resolved);
public sealed record ApiSlaEscalation(
    Guid EventId, int GrievanceId, int DepartmentId, int Level, string Reason,
    string EscalatedBy, DateTime EscalatedAtUtc);
public sealed record ApiSlaBreach(
    int GrievanceId, int DepartmentId, int CategoryId, DateTime DeadlineUtc, int CurrentStatus, int HoursOverdue);
public sealed record ApiSlaAnalytics(
    int TotalTracked,
    int ActiveCases,
    int ApproachingDeadline,
    int BreachedCases,
    int ResolvedCases,
    int ResolvedOnTime,
    double? CompliancePercentage,
    double? AverageResolutionHours,
    IReadOnlyList<ApiSlaDepartmentMetric> Departments,
    IReadOnlyList<ApiSlaTrendPoint> Trends,
    IReadOnlyList<ApiSlaEscalation> RecentEscalations,
    IReadOnlyList<ApiSlaBreach> Breaches);
