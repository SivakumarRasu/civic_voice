using CivicVoice.Department.API.Data;
using CivicVoice.Department.API.Services;
using CivicVoice.Shared.Hosting;
using Azure.Messaging.ServiceBus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.StackExchangeRedis;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCivicVoiceApi(builder.Configuration, requireServiceAuthentication: true);
builder.Services.AddDbContext<DepartmentDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DepartmentDatabase")
        ?? throw new InvalidOperationException("ConnectionStrings:DepartmentDatabase must be configured.")));
var redisConnection = builder.Configuration.GetConnectionString("Redis");
if (string.IsNullOrWhiteSpace(redisConnection))
{
    builder.Services.AddDistributedMemoryCache();
}
else
{
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = redisConnection;
        options.InstanceName = "CivicVoice:Department:";
    });
}
builder.Services.AddScoped<DepartmentService>();
var serviceBusConnection = builder.Configuration["ServiceBus:ConnectionString"];
if (!string.IsNullOrWhiteSpace(serviceBusConnection))
{
    builder.Services.AddSingleton(new ServiceBusClient(serviceBusConnection));
    builder.Services.AddHostedService<DepartmentEventSubscriber>();
}

var app = builder.Build();
app.UseCivicVoiceApiInfrastructure();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

var applyMigrations = builder.Configuration.GetValue("DatabaseInitialization:ApplyMigrations", true);
var seedDevelopmentData = builder.Configuration.GetValue("DatabaseInitialization:SeedDevelopmentData",
    app.Environment.IsDevelopment());
if (applyMigrations || (app.Environment.IsDevelopment() && seedDevelopmentData))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<DepartmentDbContext>();
    if (applyMigrations)
    {
        await db.Database.MigrateAsync();
    }
    if (app.Environment.IsDevelopment() && seedDevelopmentData)
    {
        await db.SeedDevelopmentDataAsync();
    }
}

app.Run();
