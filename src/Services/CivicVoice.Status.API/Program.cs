using Azure.Messaging.ServiceBus;
using CivicVoice.Shared.Hosting;
using CivicVoice.Status.API.Data;
using CivicVoice.Status.API.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCivicVoiceApi(builder.Configuration, requireServiceAuthentication: true);
builder.Services.AddDbContext<StatusDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("StatusDatabase")
        ?? throw new InvalidOperationException("ConnectionStrings:StatusDatabase must be configured.")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<StatusService>();
var serviceBusConnection = builder.Configuration["ServiceBus:ConnectionString"];
if (!string.IsNullOrWhiteSpace(serviceBusConnection))
{
    builder.Services.AddSingleton(new ServiceBusClient(serviceBusConnection));
    builder.Services.AddHostedService<StatusEventSubscriber>();
}

var app = builder.Build();
app.UseCivicVoiceApiInfrastructure();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<StatusDbContext>();
    await db.Database.MigrateAsync();
    if (app.Environment.IsDevelopment())
    {
        await db.SeedDevelopmentDataAsync();
    }
}

app.Run();
