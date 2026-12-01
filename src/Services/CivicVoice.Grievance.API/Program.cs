using CivicVoice.Grievance.API.Data;
using CivicVoice.Grievance.API.Services;
using CivicVoice.Shared.Hosting;
using CivicVoice.Shared.Security;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCivicVoiceApi(builder.Configuration, requireServiceAuthentication: true);
builder.Services.AddDbContext<GrievanceDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("GrievanceDatabase")
        ?? throw new InvalidOperationException("ConnectionStrings:GrievanceDatabase must be configured.")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient<IDepartmentApiClient, DepartmentApiClient>(client =>
{
    client.BaseAddress = new Uri(
        builder.Configuration["DepartmentServiceUrl"] ?? "http://localhost:5003/");
    client.DefaultRequestHeaders.Add(
        ApiPolicies.ServiceKeyHeader,
        builder.Configuration[ApiPolicies.ServiceKeyConfiguration]
        ?? throw new InvalidOperationException("ServiceAuthentication:ApiKey must be configured."));
});
builder.Services.AddScoped<GrievanceService>();
builder.Services.AddSingleton<IBlobAttachmentStorage, BlobAttachmentStorage>();
builder.Services.AddSingleton<ServiceBusOutboxPublisher>();
builder.Services.AddHostedService<OutboxDispatcher>();

var app = builder.Build();
app.UseCivicVoiceApiInfrastructure();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<GrievanceDbContext>();
    await db.Database.MigrateAsync();
    if (app.Environment.IsDevelopment())
    {
        await db.SeedDevelopmentDataAsync();
    }
}

app.Run();
