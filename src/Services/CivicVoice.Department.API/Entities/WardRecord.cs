using System.ComponentModel.DataAnnotations;

namespace CivicVoice.Department.API.Entities;

public sealed class WardRecord
{
    public int Id { get; set; }
    [MaxLength(100)] public required string Name { get; set; }
    [MaxLength(200)] public string? Area { get; set; }
    [MaxLength(6)] public string? Pincode { get; set; }
    public bool IsActive { get; set; } = true;
}
