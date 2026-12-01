using System.ComponentModel.DataAnnotations;

namespace CivicVoice.Department.API.Entities;

public sealed class OfficerDepartmentRecord
{
    public long Id { get; set; }
    [MaxLength(450)] public required string OfficerId { get; set; }
    public int DepartmentId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public DepartmentRecord Department { get; set; } = null!;
}
