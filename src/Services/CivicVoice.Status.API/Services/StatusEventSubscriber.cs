using Azure.Messaging.ServiceBus;
using CivicVoice.Shared.Hosting;
using CivicVoice.Status.API.Models;

namespace CivicVoice.Status.API.Services;

public sealed class StatusEventSubscriber(
    ServiceBusClient client,
    IConfiguration configuration,
    ILogger<StatusEventSubscriber> logger,
    IServiceScopeFactory scopeFactory)
    : ServiceBusTopicSubscriber(client, configuration, logger, "ServiceBus:StatusSubscription")
{
    protected override async Task HandleEventAsync(ServiceBusReceivedMessage message, CancellationToken ct)
    {
        if (EventSubject(message) != "GrievanceStatusChanged")
        {
            throw new System.Text.Json.JsonException(
                $"Unsupported event subject '{EventSubject(message)}' for Status Service.");
        }

        var status = Deserialize<CivicVoice.Shared.Contracts.GrievanceStatusChanged>(message);
        await using var scope = scopeFactory.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<StatusService>();
        await service.RecordAsync(new RecordStatusRequest
        {
            EventId = status.EventId,
            GrievanceId = status.GrievanceId,
            DepartmentId = status.DepartmentId,
            CategoryId = status.CategoryId,
            OldStatus = status.OldStatus,
            NewStatus = status.NewStatus,
            CreatedAtUtc = status.CreatedAtUtc,
            ChangedAtUtc = status.ChangedAtUtc,
            ChangedBy = status.ChangedBy,
            DueAtUtc = status.DueAtUtc
        }, ct);
    }
}
