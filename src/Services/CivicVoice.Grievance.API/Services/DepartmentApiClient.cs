using System.Net;
using System.Net.Http.Json;
using CivicVoice.Shared.Contracts;

namespace CivicVoice.Grievance.API.Services;

public interface IDepartmentApiClient
{
    Task<CategoryRouteResponse> RouteAsync(int categoryId, int wardId, CancellationToken ct);
    Task<IReadOnlyList<AssignmentResponse>> GetAssignmentsAsync(int grievanceId, CancellationToken ct);
    Task<bool> IsOfficerInDepartmentAsync(string officerId, int departmentId, CancellationToken ct);
}

public sealed class DepartmentApiClient(HttpClient client) : IDepartmentApiClient
{
    public async Task<CategoryRouteResponse> RouteAsync(int categoryId, int wardId, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync(
            "api/departments/route", new { CategoryId = categoryId, WardId = wardId }, ct);
        if (response.StatusCode == HttpStatusCode.UnprocessableEntity)
        {
            throw new CivicVoiceApiException(422, "Invalid grievance location or category",
                "The selected ward or category is not available.");
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new CivicVoiceApiException(StatusCodes.Status503ServiceUnavailable,
                "Department service unavailable", "Grievance routing could not be completed.");
        }

        return await response.Content.ReadFromJsonAsync<CategoryRouteResponse>(cancellationToken: ct)
            ?? throw new CivicVoiceApiException(StatusCodes.Status503ServiceUnavailable,
                "Department service unavailable", "The Department Service returned an invalid routing response.");
    }

    public async Task<IReadOnlyList<AssignmentResponse>> GetAssignmentsAsync(int grievanceId, CancellationToken ct)
    {
        using var response = await client.GetAsync($"api/assignments/grievance/{grievanceId}", ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new CivicVoiceApiException(StatusCodes.Status503ServiceUnavailable,
                "Department service unavailable", "Assignment authorization could not be checked.");
        }

        return await response.Content.ReadFromJsonAsync<List<AssignmentResponse>>(cancellationToken: ct)
            ?? throw new CivicVoiceApiException(StatusCodes.Status503ServiceUnavailable,
                "Department service unavailable", "The Department Service returned an invalid assignment response.");
    }

    public async Task<bool> IsOfficerInDepartmentAsync(string officerId, int departmentId, CancellationToken ct)
    {
        using var response = await client.GetAsync(
            $"api/departments/{departmentId}/officers/{Uri.EscapeDataString(officerId)}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new CivicVoiceApiException(StatusCodes.Status503ServiceUnavailable,
                "Department service unavailable", "Officer authorization could not be checked.");
        }

        return true;
    }
}

public sealed record AssignmentResponse(
    long Id,
    Guid EventId,
    int GrievanceId,
    int DepartmentId,
    string? OfficerId,
    bool IsActive,
    DateTime AssignedAtUtc);
