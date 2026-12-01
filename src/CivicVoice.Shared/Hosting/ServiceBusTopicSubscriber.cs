using System.Text.Json;
using Azure.Messaging.ServiceBus;
using CivicVoice.Shared.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CivicVoice.Shared.Hosting;

public abstract class ServiceBusTopicSubscriber(
    ServiceBusClient client,
    IConfiguration configuration,
    ILogger logger,
    string subscriptionSetting) : BackgroundService
{
    private static readonly JsonSerializerOptions EventJsonOptions = new(JsonSerializerDefaults.Web);

    protected abstract Task HandleEventAsync(ServiceBusReceivedMessage message, CancellationToken ct);

    protected T Deserialize<T>(ServiceBusReceivedMessage message) =>
        message.Body.ToObjectFromJson<T>(EventJsonOptions)
        ?? throw new JsonException($"Event '{message.Subject}' contained an empty payload.");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var topic = configuration["ServiceBus:TopicName"];
        var subscription = configuration[subscriptionSetting];
        if (string.IsNullOrWhiteSpace(topic) || string.IsNullOrWhiteSpace(subscription))
        {
            throw new InvalidOperationException(
                $"Service Bus subscriber requires ServiceBus:TopicName and {subscriptionSetting}.");
        }

        await using var processor = client.CreateProcessor(topic, subscription,
            new ServiceBusProcessorOptions { AutoCompleteMessages = false, MaxConcurrentCalls = 8 });
        processor.ProcessMessageAsync += async args =>
        {
            try
            {
                await HandleEventAsync(args.Message, args.CancellationToken);
                await args.CompleteMessageAsync(args.Message, args.CancellationToken);
            }
            catch (JsonException exception)
            {
                logger.LogError(exception, "Dead-lettering malformed Service Bus event {MessageId}", args.Message.MessageId);
                await args.DeadLetterMessageAsync(args.Message, "Invalid event", exception.Message,
                    args.CancellationToken);
            }
            catch (CivicVoiceApiException exception) when (exception.StatusCode is >= 400 and < 500)
            {
                logger.LogError(exception, "Dead-lettering invalid Service Bus event {MessageId}", args.Message.MessageId);
                await args.DeadLetterMessageAsync(args.Message, "Invalid event", exception.Message,
                    args.CancellationToken);
            }
        };
        processor.ProcessErrorAsync += args =>
        {
            logger.LogError(args.Exception, "Service Bus processing failed for entity {EntityPath}", args.EntityPath);
            return Task.CompletedTask;
        };

        await processor.StartProcessingAsync(stoppingToken);
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            await processor.StopProcessingAsync(CancellationToken.None);
        }
    }

    protected static string EventSubject(ServiceBusReceivedMessage message) => message.Subject ?? string.Empty;
}
