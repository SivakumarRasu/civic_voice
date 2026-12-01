using CivicVoice.Shared.Middleware;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CivicVoice.Shared.Hosting;

public static class CivicVoiceServiceExtensions
{
    public static IServiceCollection AddCivicVoiceApi(this IServiceCollection services)
    {
        services.AddControllers();
        services.AddOpenApi();
        services.AddHealthChecks();
        services.AddExceptionHandler<CivicVoiceExceptionHandler>();
        services.AddProblemDetails();
        services.AddLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddJsonConsole();
        });

        return services;
    }

    public static WebApplication UseCivicVoiceApiInfrastructure(this WebApplication app)
    {
        app.UseExceptionHandler();

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
        }

        app.MapHealthChecks("/health");
        return app;
    }
}
