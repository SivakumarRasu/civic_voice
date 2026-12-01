using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask;
using Microsoft.DurableTask.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;

namespace CivicVoice.Functions.Functions;

public sealed class SlaEscalationFunctions(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<SlaEscalationFunctions> logger)
{
    private const string ServiceKeyConfiguration = "ServiceAuthentication:ApiKey";
    private const string ServiceKeyHeader = "X-Service-Key";

    [Function(nameof(StartSlaEscalationSweep))]
    public async Task StartSlaEscalationSweep(
        [TimerTrigger("0 */5 * * * *")] TimerInfo timer,
        [DurableClient] DurableTaskClient durableClient,
        CancellationToken cancellationToken)
    {
        var instanceId = await durableClient.ScheduleNewOrchestrationInstanceAsync(
            nameof(RunSlaEscalationSweep),
            new StartOrchestrationOptions { InstanceId = Guid.NewGuid().ToString("N") },
            cancellationToken);
        logger.LogInformation("Started SLA escalation sweep {InstanceId}; timer past due: {IsPastDue}",
            instanceId, timer.IsPastDue);
    }

    [Function(nameof(RunSlaEscalationSweep))]
    public static async Task<int> RunSlaEscalationSweep(
        [OrchestrationTrigger] TaskOrchestrationContext context)
    {
        var breaches = await context.CallActivityAsync<List<SlaBreach>>(
            nameof(GetBreaches), string.Empty);
        foreach (var breach in breaches)
        {
            await context.CallActivityAsync(nameof(Escalate), breach);
        }

        return breaches.Count;
    }

    [Function(nameof(GetBreaches))]
    public async Task<List<SlaBreach>> GetBreaches(
        [ActivityTrigger] string _,
        CancellationToken cancellationToken)
    {
        using var request = CreateServiceRequest(HttpMethod.Get, "api/sla/breaches");
        using var response = await httpClientFactory.CreateClient().SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<List<SlaBreach>>(cancellationToken)
            ?? throw new InvalidOperationException("Status API returned an empty SLA breach list.");
    }

    [Function(nameof(Escalate))]
    public async Task Escalate(
        [ActivityTrigger] SlaBreach breach,
        CancellationToken cancellationToken)
    {
        var requestBody = new EscalationRequest(
            CreateEventId(breach),
            breach.GrievanceId,
            "Automatically escalated after the SLA deadline.");
        using var request = CreateServiceRequest(HttpMethod.Post, "api/sla/escalate");
        request.Content = JsonContent.Create(requestBody);
        using var response = await httpClientFactory.CreateClient().SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            logger.LogInformation(
                "Skipped SLA escalation for grievance {GrievanceId}; it is no longer eligible.",
                breach.GrievanceId);
            return;
        }

        response.EnsureSuccessStatusCode();
        logger.LogInformation("Escalated breached grievance {GrievanceId}", breach.GrievanceId);
    }

    private HttpRequestMessage CreateServiceRequest(HttpMethod method, string path)
    {
        var serviceUrl = configuration["StatusServiceUrl"];
        if (!Uri.TryCreate(serviceUrl, UriKind.Absolute, out var baseUri) ||
            baseUri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException("StatusServiceUrl must be configured as an absolute HTTP(S) URL.");
        }

        var serviceKey = configuration[ServiceKeyConfiguration];
        if (string.IsNullOrWhiteSpace(serviceKey))
        {
            throw new InvalidOperationException(
                $"Service credentials must be configured using {ServiceKeyConfiguration}.");
        }

        var request = new HttpRequestMessage(method, new Uri(baseUri, path));
        request.Headers.Add(ServiceKeyHeader, serviceKey);
        return request;
    }

    private static Guid CreateEventId(SlaBreach breach)
    {
        var identity = Encoding.UTF8.GetBytes(
            $"sla-escalation:{breach.GrievanceId}:{breach.DeadlineUtc.ToUniversalTime().Ticks}");
        return new Guid(SHA256.HashData(identity).AsSpan(0, 16));
    }

    public sealed record SlaBreach(
        int GrievanceId,
        int DepartmentId,
        int CategoryId,
        DateTime DeadlineUtc,
        int CurrentStatus,
        int HoursOverdue);

    private sealed record EscalationRequest(Guid EventId, int GrievanceId, string Reason);
}
