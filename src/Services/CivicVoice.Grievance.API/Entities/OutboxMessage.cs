using System.ComponentModel.DataAnnotations;

namespace CivicVoice.Grievance.API.Entities;

public sealed class OutboxMessage
{
    public Guid Id { get; set; }
    [MaxLength(100)] public required string EventType { get; set; }
    [MaxLength(4000)] public required string Payload { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ProcessedAtUtc { get; set; }
    public DateTime? NextAttemptAtUtc { get; set; }
    public int Attempts { get; set; }
    [MaxLength(2000)] public string? LastError { get; set; }
}
