using System.ComponentModel.DataAnnotations;

namespace CivicVoice.Department.API.Entities;

public sealed class AssignmentRecord
{
    public long Id { get; set; }
    public Guid EventId { get; set; }
    public int GrievanceId { get; set; }
    public int DepartmentId { get; set; }
    [MaxLength(450)] public string? OfficerId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime AssignedAtUtc { get; set; }
    public DepartmentRecord Department { get; set; } = null!;
}
