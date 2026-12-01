namespace CivicVoice.Shared.Contracts;

public sealed record GrievanceAssignmentRequested(
    Guid EventId,
    int GrievanceId,
    int DepartmentId,
    string? OfficerId,
    DateTime AssignedAtUtc);
