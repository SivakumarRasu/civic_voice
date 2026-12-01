namespace CivicVoice.Shared.Contracts;

public sealed record GrievanceStatusChanged(
    Guid EventId,
    int GrievanceId,
    int DepartmentId,
    int CategoryId,
    GrievanceStatusCode? OldStatus,
    GrievanceStatusCode NewStatus,
    DateTime CreatedAtUtc,
    DateTime ChangedAtUtc,
    string ChangedBy,
    DateTime DueAtUtc);
