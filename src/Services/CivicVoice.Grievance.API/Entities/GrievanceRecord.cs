using System.ComponentModel.DataAnnotations;
using CivicVoice.Shared.Contracts;

namespace CivicVoice.Grievance.API.Entities;

public sealed class GrievanceRecord
{
    public int Id { get; set; }
    [MaxLength(450)] public required string CitizenId { get; set; }
    public int WardId { get; set; }
    public int CategoryId { get; set; }
    public int DepartmentId { get; set; }
    [MaxLength(2000)] public required string Description { get; set; }
    public bool IsAnonymous { get; set; }
    public GrievanceStatusCode Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime DueAtUtc { get; set; }
    [Timestamp] public byte[] RowVersion { get; set; } = [];
    public ICollection<GrievanceAttachmentRecord> Attachments { get; set; } = [];
    public ICollection<FeedbackRecord> Feedback { get; set; } = [];
}
