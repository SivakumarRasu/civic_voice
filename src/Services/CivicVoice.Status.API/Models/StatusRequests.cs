using System.ComponentModel.DataAnnotations;
using CivicVoice.Shared.Contracts;

namespace CivicVoice.Status.API.Models;

public sealed class RecordStatusRequest
{
    public Guid EventId { get; init; }
    [Range(1, int.MaxValue)] public int GrievanceId { get; init; }
    [Range(1, int.MaxValue)] public int DepartmentId { get; init; }
    [Range(1, int.MaxValue)] public int CategoryId { get; init; }
    public GrievanceStatusCode? OldStatus { get; init; }
    public GrievanceStatusCode NewStatus { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime ChangedAtUtc { get; init; }
    [Required, StringLength(450, MinimumLength = 1)] public required string ChangedBy { get; init; }
    public DateTime DueAtUtc { get; init; }
}

public sealed class EscalateSlaRequest
{
    public Guid EventId { get; init; }
    [Range(1, int.MaxValue)] public int GrievanceId { get; init; }
    [Required, StringLength(1000, MinimumLength = 3)] public required string Reason { get; init; }
}

public sealed record StatusHistoryResponse(
    Guid EventId,
    int GrievanceId,
    int DepartmentId,
    int CategoryId,
    GrievanceStatusCode? OldStatus,
    GrievanceStatusCode NewStatus,
    string ChangedBy,
    DateTime ChangedAtUtc);

public sealed record SlaBreachResponse(
    int GrievanceId,
    int DepartmentId,
    int CategoryId,
    DateTime DeadlineUtc,
    GrievanceStatusCode CurrentStatus,
    int HoursOverdue);

public sealed record SlaReportItem(
    int DepartmentId,
    int TotalTracked,
    int Open,
    int Breached,
    int Resolved);

public sealed record SlaAnalyticsResponse(
    int TotalTracked,
    int ActiveCases,
    int ApproachingDeadline,
    int BreachedCases,
    int ResolvedCases,
    int ResolvedOnTime,
    double? CompliancePercentage,
    double? AverageResolutionHours,
    IReadOnlyList<SlaDepartmentMetric> Departments,
    IReadOnlyList<SlaTrendPoint> Trends,
    IReadOnlyList<EscalationResponse> RecentEscalations,
    IReadOnlyList<SlaBreachResponse> Breaches);

public sealed record SlaDepartmentMetric(
    int DepartmentId,
    int TotalTracked,
    int Open,
    int Resolved,
    int Breached);

public sealed record SlaTrendPoint(int Year, int Month, int Created, int Resolved);

public sealed record EscalationResponse(
    Guid EventId,
    int GrievanceId,
    int DepartmentId,
    int Level,
    string Reason,
    string EscalatedBy,
    DateTime EscalatedAtUtc);
