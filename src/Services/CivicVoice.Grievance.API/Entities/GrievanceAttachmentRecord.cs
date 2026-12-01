using System.ComponentModel.DataAnnotations;

namespace CivicVoice.Grievance.API.Entities;

public sealed class GrievanceAttachmentRecord
{
    public long Id { get; set; }
    public int GrievanceId { get; set; }
    [MaxLength(255)] public required string FileName { get; set; }
    [MaxLength(100)] public required string ContentType { get; set; }
    public long SizeBytes { get; set; }
    [MaxLength(500)] public required string StorageKey { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public GrievanceRecord Grievance { get; set; } = null!;
}
