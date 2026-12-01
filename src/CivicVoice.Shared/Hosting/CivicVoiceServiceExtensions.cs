using CivicVoice.Shared.Middleware;
using CivicVoice.Shared.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CivicVoice.Shared.Hosting;

public static class CivicVoiceServiceExtensions
{
    public static IServiceCollection AddCivicVoiceApi(
        this IServiceCollection services,
        IConfiguration configuration,
        bool requireServiceAuthentication = false)
    {
        services.AddCivicVoiceAuthentication(configuration, requireServiceAuthentication);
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

    private static IServiceCollection AddCivicVoiceAuthentication(
        this IServiceCollection services,
        IConfiguration configuration,
        bool requireServiceAuthentication)
    {
        var signingKey = configuration[ApiPolicies.SigningKeyConfiguration];
        if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32)
        {
            throw new InvalidOperationException(
                "Authentication signing key is missing or shorter than 32 bytes. Configure Authentication__SigningKey.");
        }

        var issuer = configuration[ApiPolicies.IssuerConfiguration];
        var audience = configuration[ApiPolicies.AudienceConfiguration];
        if (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(audience))
        {
            throw new InvalidOperationException(
                "Authentication issuer and audience must be configured for API token validation.");
        }

        var serviceKey = configuration[ApiPolicies.ServiceKeyConfiguration];
        if (requireServiceAuthentication &&
            (string.IsNullOrWhiteSpace(serviceKey) || Encoding.UTF8.GetByteCount(serviceKey) < 32))
        {
            throw new InvalidOperationException(
                "Service API key is missing or shorter than 32 bytes. Configure ServiceAuthentication__ApiKey.");
        }

        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = issuer,
                    ValidateAudience = true,
                    ValidAudience = audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "name",
                    RoleClaimType = "role"
                };
            })
            .AddScheme<AuthenticationSchemeOptions, ServiceKeyAuthenticationHandler>(
                ApiPolicies.Service,
                _ => { });

        services.AddAuthorization(options =>
        {
            options.AddPolicy(ApiPolicies.Service, policy =>
                policy.AddAuthenticationSchemes(ApiPolicies.Service)
                    .RequireAuthenticatedUser()
                    .RequireClaim("service", "true"));

            options.AddPolicy(ApiPolicies.CommissionerOrService, policy =>
                policy.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme, ApiPolicies.Service)
                    .RequireAuthenticatedUser()
                    .RequireAssertion(context =>
                        context.User.IsInRole("Commissioner") ||
                        context.User.HasClaim("service", "true")));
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
