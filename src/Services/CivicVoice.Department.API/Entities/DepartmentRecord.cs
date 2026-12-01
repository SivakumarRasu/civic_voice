using System.ComponentModel.DataAnnotations;

namespace CivicVoice.Department.API.Entities;

public sealed class DepartmentRecord
{
    public int Id { get; set; }
    [MaxLength(150)] public required string Name { get; set; }
    [MaxLength(200)] public required string Email { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<CategoryRecord> Categories { get; set; } = [];
}
