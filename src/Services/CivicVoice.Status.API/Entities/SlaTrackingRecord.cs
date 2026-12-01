using CivicVoice.Shared.Contracts;

namespace CivicVoice.Status.API.Entities;

public sealed class SlaTrackingRecord
{
    public int GrievanceId { get; set; }
    public int DepartmentId { get; set; }
    public int CategoryId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime DeadlineUtc { get; set; }
    public GrievanceStatusCode CurrentStatus { get; set; }
    public DateTime LastUpdatedAtUtc { get; set; }
}
