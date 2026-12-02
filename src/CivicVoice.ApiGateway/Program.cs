using System.Net;
using CivicVoice.Shared.Hosting;
using Microsoft.AspNetCore.HttpOverrides;
using Ocelot.DependencyInjection;
using Ocelot.Middleware;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCivicVoiceApi(builder.Configuration);
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    var configuredProxies = builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [];
    foreach (var proxy in configuredProxies)
    {
        if (!IPAddress.TryParse(proxy, out var address))
        {
            throw new InvalidOperationException($"ReverseProxy:KnownProxies contains an invalid IP address: '{proxy}'.");
        }

        options.KnownProxies.Add(address);
    }
});
builder.Configuration
    .AddJsonFile("ocelot.json", optional: false, reloadOnChange: true)
    .AddJsonFile($"ocelot.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();
builder.Services.AddOcelot(builder.Configuration);

var app = builder.Build();
app.UseForwardedHeaders();
app.UseCivicVoiceApiInfrastructure();
app.Use(async (context, next) =>
{
    if (context.Request.Path == "/health" && HttpMethods.IsGet(context.Request.Method))
    {
        context.Response.ContentType = "text/plain";
        await context.Response.WriteAsync("Healthy", context.RequestAborted);
        return;
    }

    context.Request.Headers["X-CV-Rate-Client"] =
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    await next();
});
await app.UseOcelot();
app.Run();
