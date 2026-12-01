using System.Text;
using Azure.Messaging.ServiceBus;
using CivicVoice.Grievance.API.Entities;

namespace CivicVoice.Grievance.API.Services;

public sealed class ServiceBusOutboxPublisher : IAsyncDisposable
{
    private readonly ServiceBusClient? _client;
    private readonly string? _topicName;

    public ServiceBusOutboxPublisher(IConfiguration configuration)
    {
        var transport = configuration["EventDelivery:Transport"] ?? "Http";
        if (transport.Equals("Http", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!transport.Equals("ServiceBus", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("EventDelivery:Transport must be Http or ServiceBus.");
        }

        var connectionString = configuration["ServiceBus:ConnectionString"];
        _topicName = configuration["ServiceBus:TopicName"];
        if (string.IsNullOrWhiteSpace(connectionString) || string.IsNullOrWhiteSpace(_topicName))
        {
            throw new InvalidOperationException(
                "Service Bus transport requires ServiceBus:ConnectionString and ServiceBus:TopicName.");
        }

        _client = new ServiceBusClient(connectionString);
    }

    public bool IsEnabled => _client is not null;

    public async Task PublishAsync(OutboxMessage message, CancellationToken ct)
    {
        var client = _client
            ?? throw new InvalidOperationException("Service Bus event publishing is not enabled.");
        var sender = client.CreateSender(_topicName);
        await using (sender.ConfigureAwait(false))
        {
            var serviceBusMessage = new ServiceBusMessage(Encoding.UTF8.GetBytes(message.Payload))
            {
                ContentType = "application/json",
                MessageId = message.Id.ToString("N"),
                Subject = message.EventType,
                CorrelationId = message.Id.ToString("N")
            };
            await sender.SendMessageAsync(serviceBusMessage, ct);
        }
    }

    public ValueTask DisposeAsync() =>
        _client?.DisposeAsync() ?? ValueTask.CompletedTask;
}
