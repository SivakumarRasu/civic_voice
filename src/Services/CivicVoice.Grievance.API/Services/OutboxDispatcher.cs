using System.Net.Http.Json;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using CivicVoice.Grievance.API.Data;
using CivicVoice.Grievance.API.Entities;
using CivicVoice.Shared.Contracts;
using CivicVoice.Shared.Security;
using Microsoft.EntityFrameworkCore;

namespace CivicVoice.Grievance.API.Services;

public sealed class OutboxDispatcher(
    IServiceScopeFactory scopeFactory,
    IHttpClientFactory httpClientFactory,
    ServiceBusOutboxPublisher serviceBusPublisher,
    IConfiguration configuration,
    ILogger<OutboxDispatcher> logger,
    TimeProvider timeProvider) : BackgroundService
{
    private static readonly JsonSerializerOptions EventJsonOptions = new(JsonSerializerDefaults.Web);
    private const int BatchSize = 25;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await DispatchBatchAsync(stoppingToken);
            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        }
    }

    private async Task DispatchBatchAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<GrievanceDbContext>();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var messages = await db.Outbox
            .Where(x => x.ProcessedAtUtc == null &&
                        (x.NextAttemptAtUtc == null || x.NextAttemptAtUtc <= now))
            .OrderBy(x => x.CreatedAtUtc)
            .Take(BatchSize)
            .ToListAsync(ct);

        foreach (var message in messages)
        {
            var error = await DispatchAsync(message, ct);
            if (error is null)
            {
                message.ProcessedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
                message.LastError = null;
            }
            else
            {
                message.Attempts++;
                message.LastError = error.Length > 2000 ? error[..2000] : error;
                var delaySeconds = Math.Min(300, Math.Pow(2, Math.Min(message.Attempts, 8)));
                message.NextAttemptAtUtc = timeProvider.GetUtcNow().UtcDateTime.AddSeconds(delaySeconds);
                logger.LogWarning(
                    "Outbox message {EventId} ({EventType}) attempt {Attempts} failed; retry scheduled at {NextAttemptAtUtc}: {Error}",
                    message.Id, message.EventType, message.Attempts, message.NextAttemptAtUtc, message.LastError);
            }
        }

        if (messages.Count > 0)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task<string?> DispatchAsync(OutboxMessage message, CancellationToken ct)
    {
        try
        {
            if (serviceBusPublisher.IsEnabled)
            {
                if (message.EventType is not ("GrievanceStatusChanged" or "GrievanceAssignmentRequested"))
                {
                    throw new JsonException($"Unsupported outbox event type '{message.EventType}'.");
                }

                await serviceBusPublisher.PublishAsync(message, ct);
                return null;
            }

            if (message.EventType == "GrievanceStatusChanged")
            {
                var statusError = await SendAsync(
                    BuildRequest("StatusServiceUrl", "api/status/history", message.Payload), ct);
                return statusError ?? await SendAsync(
                    BuildRequest("DepartmentServiceUrl", "api/assignments/grievance-status", message.Payload), ct);
            }

            if (message.EventType != "GrievanceAssignmentRequested")
            {
                throw new JsonException($"Unsupported outbox event type '{message.EventType}'.");
            }

            return await SendAsync(
                BuildRequest("DepartmentServiceUrl", "api/assignments", message.Payload), ct);
        }
        catch (HttpRequestException exception)
        {
            return $"Downstream request failed: {exception.Message}";
        }
        catch (JsonException exception)
        {
            logger.LogError(exception, "Invalid outbox payload for message {EventId}", message.Id);
            return $"Invalid outbox payload: {exception.Message}";
        }
        catch (ServiceBusException exception)
        {
            logger.LogWarning(exception, "Service Bus rejected outbox message {EventId}", message.Id);
            return $"Service Bus delivery failed: {exception.Message}";
        }
    }

    private async Task<string?> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        using (request)
        using (var response = await httpClientFactory.CreateClient().SendAsync(request, ct))
        {
            return response.IsSuccessStatusCode
                ? null
                : $"Downstream service returned HTTP {(int)response.StatusCode}.";
        }
    }

    private HttpRequestMessage BuildRequest(string urlConfiguration, string path, string payload)
    {
        var baseAddress = configuration[urlConfiguration];
        if (!Uri.TryCreate(baseAddress, UriKind.Absolute, out var serviceUri) ||
            serviceUri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException($"A valid URL must be configured using {urlConfiguration}.");
        }

        var apiKey = configuration[ApiPolicies.ServiceKeyConfiguration];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException(
                $"Service credentials must be configured using {ApiPolicies.ServiceKeyConfiguration}.");
        }

        var request = new HttpRequestMessage(HttpMethod.Post, new Uri(serviceUri, path))
        {
            Content = JsonContent.Create(
                JsonDocument.Parse(payload).RootElement,
                options: EventJsonOptions)
        };
        request.Headers.Add(ApiPolicies.ServiceKeyHeader, apiKey);
        return request;
    }
}
