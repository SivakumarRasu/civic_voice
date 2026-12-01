using System.Diagnostics;
using CivicVoice.Shared.Contracts;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CivicVoice.Shared.Middleware;

public sealed class CivicVoiceExceptionHandler(
    ILogger<CivicVoiceExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;
        var knownError = exception as CivicVoiceApiException;
        if (knownError is null)
        {
            logger.LogError(
                exception,
                "Unhandled exception processing {Method} {Path} with trace ID {TraceId}",
                httpContext.Request.Method,
                httpContext.Request.Path,
                traceId);
        }
        else
        {
            logger.LogInformation(
                "Request {Method} {Path} rejected with status {StatusCode}: {Detail}",
                httpContext.Request.Method,
                httpContext.Request.Path,
                knownError.StatusCode,
                knownError.Message);
        }

        var problem = new ProblemDetails
        {
            Status = knownError?.StatusCode ?? StatusCodes.Status500InternalServerError,
            Title = knownError?.Title ?? "An unexpected error occurred.",
            Detail = knownError?.Message,
            Instance = httpContext.Request.Path
        };
        problem.Extensions["traceId"] = traceId;

        httpContext.Response.StatusCode = problem.Status.Value;
        await httpContext.RequestServices
            .GetRequiredService<IProblemDetailsService>()
            .WriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = problem
            });
        return true;
    }
}
