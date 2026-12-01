using System.Net.Http.Json;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Http;

namespace CivicVoice.Web.Services;

public sealed class CivicVoiceApiClient(HttpClient httpClient)
{
    public async Task<IReadOnlyList<ApiCategory>> GetCategoriesAsync(CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<IReadOnlyList<ApiCategory>>(
            "api/v1/categories", ct) ?? throw new InvalidOperationException("Category API returned an empty response.");

    public async Task<IReadOnlyList<ApiWard>> GetWardsAsync(CancellationToken ct) =>
        await httpClient.GetFromJsonAsync<IReadOnlyList<ApiWard>>(
            "api/v1/wards", ct) ?? throw new InvalidOperationException("Ward API returned an empty response.");

    public async Task<ApiGrievance> CreateGrievanceAsync(ApiCreateGrievance request, CancellationToken ct)
    {
        using var response = await httpClient.PostAsJsonAsync("api/v1/grievances", request, ct);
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
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<ApiGrievance>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Grievance API returned an empty response.");
    }
}

public sealed record ApiCategory(int Id, string Name, string? Description, int SlaHours, int DepartmentId);
public sealed record ApiWard(int Id, string Name, string? Area, string? Pincode);
public sealed record ApiCreateGrievance(
    int WardId, int CategoryId, string Description, bool IsAnonymous, ApiPhotograph? Photograph = null);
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
public sealed record ApiAttachment(long Id, string FileName, string ContentType, long SizeBytes, string StorageKey, DateTime CreatedAtUtc);
