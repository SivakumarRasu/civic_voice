using System.ComponentModel.DataAnnotations;

namespace CivicVoice.Department.API.Entities;

public sealed class CategoryRecord
{
    public int Id { get; set; }
    [MaxLength(150)] public required string Name { get; set; }
    [MaxLength(500)] public string? Description { get; set; }
    public int DefaultSlaHours { get; set; }
    public int DepartmentId { get; set; }
    public bool IsActive { get; set; } = true;
    public DepartmentRecord Department { get; set; } = null!;
}
