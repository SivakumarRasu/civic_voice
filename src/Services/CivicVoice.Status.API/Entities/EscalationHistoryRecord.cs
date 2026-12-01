using System.ComponentModel.DataAnnotations;

namespace CivicVoice.Status.API.Entities;

public sealed class EscalationHistoryRecord
{
    public long Id { get; set; }
    public Guid EventId { get; set; }
    public int GrievanceId { get; set; }
    public int DepartmentId { get; set; }
    public int Level { get; set; }
    [MaxLength(1000)] public required string Reason { get; set; }
    [MaxLength(450)] public required string EscalatedBy { get; set; }
    public DateTime EscalatedAtUtc { get; set; }
}
