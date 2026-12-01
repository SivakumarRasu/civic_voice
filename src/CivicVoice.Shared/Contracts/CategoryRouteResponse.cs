namespace CivicVoice.Shared.Contracts;

public sealed record CategoryRouteResponse(
    int CategoryId,
    int DepartmentId,
    int WardId,
    int SlaHours);
