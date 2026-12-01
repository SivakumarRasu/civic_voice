using System.ComponentModel.DataAnnotations;

namespace CivicVoice.Grievance.API.Entities;

public sealed class FeedbackRecord
{
    public long Id { get; set; }
    public int GrievanceId { get; set; }
    [MaxLength(450)] public required string CitizenId { get; set; }
    public int Rating { get; set; }
    [MaxLength(1000)] public string? Comments { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public GrievanceRecord Grievance { get; set; } = null!;
}
