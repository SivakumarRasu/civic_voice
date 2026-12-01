using System.ComponentModel.DataAnnotations;
using CivicVoice.Shared.Contracts;

namespace CivicVoice.Grievance.API.Models;

public sealed class CreateGrievanceRequest
{
    [Range(1, int.MaxValue)] public int WardId { get; init; }
    [Range(1, int.MaxValue)] public int CategoryId { get; init; }
    [Required, StringLength(2000, MinimumLength = 10)]
    public required string Description { get; init; }
    public bool IsAnonymous { get; init; }
    public PhotographMetadataRequest? Photograph { get; init; }
}

public sealed class PhotographMetadataRequest
{
    [Required, StringLength(255, MinimumLength = 1)]
    public required string FileName { get; init; }
    [Required, StringLength(100)]
    public required string ContentType { get; init; }
    [Range(1, 5 * 1024 * 1024)]
    public long SizeBytes { get; init; }
    [Required, StringLength(500, MinimumLength = 1)]
    public required string StorageKey { get; init; }
}

public sealed class UpdateGrievanceStatusRequest
{
    public GrievanceStatusCode Status { get; init; }
}

public sealed class SubmitFeedbackRequest
{
    [Range(1, 5)] public int Rating { get; init; }
    [StringLength(1000)] public string? Comments { get; init; }
}

public sealed class GrievanceListQuery
{
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 20;
    [StringLength(200)] public string? Search { get; set; }
    public GrievanceStatusCode? Status { get; set; }
    [Range(1, int.MaxValue)] public int? WardId { get; set; }
    [Range(1, int.MaxValue)] public int? CategoryId { get; set; }
    [Range(1, int.MaxValue)] public int? DepartmentId { get; set; }
    public string? CitizenId { get; set; }
    public DateTime? FromUtc { get; set; }
    public DateTime? ToUtc { get; set; }
    public bool OverdueOnly { get; set; }
    [StringLength(20)] public string? SlaStatus { get; set; }
    [StringLength(30)] public string? SortBy { get; set; }
    public bool SortDescending { get; set; } = true;
}

public sealed record AttachmentResponse(
    long Id, string FileName, string ContentType, long SizeBytes, string StorageKey, DateTime CreatedAtUtc);

public sealed record GrievanceResponse(
    int Id,
    string CitizenId,
    int WardId,
    int CategoryId,
    int DepartmentId,
    string Description,
    bool IsAnonymous,
    GrievanceStatusCode Status,
    DateTime CreatedAtUtc,
    DateTime DueAtUtc,
    string RowVersion,
    IReadOnlyList<AttachmentResponse> Attachments);

public sealed record PublicGrievanceResponse(
    int Id,
    int WardId,
    int CategoryId,
    int DepartmentId,
    string Description,
    bool IsAnonymous,
    GrievanceStatusCode Status,
    DateTime CreatedAtUtc,
    DateTime DueAtUtc);

public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

public sealed record FeedbackResponse(
    long Id, int GrievanceId, string CitizenId, int Rating, string? Comments, DateTime CreatedAtUtc);
