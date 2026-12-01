using Azure.Messaging.ServiceBus;
using CivicVoice.Department.API.Models;
using CivicVoice.Shared.Contracts;
using CivicVoice.Shared.Hosting;

namespace CivicVoice.Department.API.Services;

public sealed class DepartmentEventSubscriber(
    ServiceBusClient client,
    IConfiguration configuration,
    ILogger<DepartmentEventSubscriber> logger,
    IServiceScopeFactory scopeFactory)
    : ServiceBusTopicSubscriber(client, configuration, logger, "ServiceBus:DepartmentSubscription")
{
    protected override async Task HandleEventAsync(ServiceBusReceivedMessage message, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<DepartmentService>();
        switch (EventSubject(message))
        {
            case "GrievanceAssignmentRequested":
                var assignment = Deserialize<GrievanceAssignmentRequested>(message);
                await service.AssignAsync(new CreateAssignmentRequest
                {
                    EventId = assignment.EventId,
                    GrievanceId = assignment.GrievanceId,
                    DepartmentId = assignment.DepartmentId,
                    OfficerId = assignment.OfficerId,
                    AssignedAtUtc = assignment.AssignedAtUtc
                }, ct);
                break;
            case "GrievanceStatusChanged":
                await service.CompleteAssignmentsAsync(Deserialize<GrievanceStatusChanged>(message), ct);
                break;
            default:
                throw new System.Text.Json.JsonException($"Unsupported event subject '{EventSubject(message)}'.");
        }
    }
}
