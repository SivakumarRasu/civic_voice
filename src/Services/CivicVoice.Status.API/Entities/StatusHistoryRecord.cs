using System.ComponentModel.DataAnnotations;
using CivicVoice.Shared.Contracts;

namespace CivicVoice.Status.API.Entities;

public sealed class StatusHistoryRecord
{
    public long Id { get; set; }
    public Guid EventId { get; set; }
    public int GrievanceId { get; set; }
    public int DepartmentId { get; set; }
    public int CategoryId { get; set; }
    public GrievanceStatusCode? OldStatus { get; set; }
    public GrievanceStatusCode NewStatus { get; set; }
    [MaxLength(450)] public required string ChangedBy { get; set; }
    public DateTime ChangedAtUtc { get; set; }
}
