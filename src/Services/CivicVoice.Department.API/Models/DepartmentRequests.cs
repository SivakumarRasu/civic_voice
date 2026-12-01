using System.ComponentModel.DataAnnotations;

namespace CivicVoice.Department.API.Models;

public sealed class CreateDepartmentRequest
{
    [Required, StringLength(150, MinimumLength = 2)]
    public required string Name { get; init; }
    [Required, EmailAddress, StringLength(200)]
    public required string Email { get; init; }
}

public sealed class CreateCategoryRequest
{
    [Required, StringLength(150, MinimumLength = 2)]
    public required string Name { get; init; }
    [StringLength(500)]
    public string? Description { get; init; }
    [Range(1, 720)]
    public int SlaHours { get; init; }
    [Range(1, int.MaxValue)]
    public int DepartmentId { get; init; }
}

public sealed class CreateWardRequest
{
    [Required, StringLength(100, MinimumLength = 2)]
    public required string Name { get; init; }
    [StringLength(200)]
    public string? Area { get; init; }
    [RegularExpression(@"^\d{6}$")]
    public string? Pincode { get; init; }
}

public sealed class RouteRequest
{
    [Range(1, int.MaxValue)]
    public int CategoryId { get; init; }
    [Range(1, int.MaxValue)]
    public int WardId { get; init; }
}

public sealed class CreateAssignmentRequest
{
    public Guid? EventId { get; init; }
    [Range(1, int.MaxValue)]
    public int GrievanceId { get; init; }
    [Range(1, int.MaxValue)]
    public int DepartmentId { get; init; }
    [StringLength(450)]
    public string? OfficerId { get; init; }
    public DateTime? AssignedAtUtc { get; init; }
}

public sealed record DepartmentResponse(int Id, string Name, string Email, bool IsActive);
public sealed record CategoryResponse(int Id, string Name, string? Description, int SlaHours, int DepartmentId);
public sealed record WardResponse(int Id, string Name, string? Area, string? Pincode);
public sealed record AssignmentResponse(
    long Id,
    Guid EventId,
    int GrievanceId,
    int DepartmentId,
    string? OfficerId,
    bool IsActive,
    DateTime AssignedAtUtc);
public sealed record DepartmentWorkloadResponse(int DepartmentId, int ActiveAssignments);
public sealed record OfficerDepartmentRequest
{
    [Required, StringLength(450, MinimumLength = 1)]
    public required string OfficerId { get; init; }
}
