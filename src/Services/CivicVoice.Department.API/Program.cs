using CivicVoice.Department.API.Data;
using CivicVoice.Department.API.Services;
using CivicVoice.Shared.Hosting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCivicVoiceApi(builder.Configuration, requireServiceAuthentication: true);
builder.Services.AddDbContext<DepartmentDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DepartmentDatabase")
        ?? throw new InvalidOperationException("ConnectionStrings:DepartmentDatabase must be configured.")));
builder.Services.AddScoped<DepartmentService>();

var app = builder.Build();
app.UseCivicVoiceApiInfrastructure();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<DepartmentDbContext>();
    await db.Database.MigrateAsync();
    if (app.Environment.IsDevelopment())
    {
        await db.SeedDevelopmentDataAsync();
    }
}

app.Run();
