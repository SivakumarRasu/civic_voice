using CivicVoice.Department.API.Data;
using CivicVoice.Infrastructure.Data;
using CivicVoice.Infrastructure.Identity;
using CivicVoice.UserAdmin;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

if (args.Length != 1 || args[0] != "--production" ||
    !string.Equals(Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"), "Production", StringComparison.Ordinal) ||
    !string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Production", StringComparison.Ordinal))
{
    Console.Error.WriteLine("ERROR: Run this tool through manage-users.sh in Production mode.");
    return 2;
}

var mvcConnection = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
var departmentConnection = Environment.GetEnvironmentVariable("ConnectionStrings__DepartmentDatabase");
try
{
    ProductionConnectionValidator.Validate(mvcConnection, "CivicVoiceDb", "ConnectionStrings__DefaultConnection");
    ProductionConnectionValidator.Validate(
        departmentConnection,
        "CivicVoiceDepartmentDB",
        "ConnectionStrings__DepartmentDatabase");
}
catch (InvalidOperationException exception)
{
    Console.Error.WriteLine($"ERROR: {exception.Message}");
    return 2;
}

try
{
    var services = new ServiceCollection();
    services.AddLogging(logging => logging.AddSimpleConsole(options =>
    {
        options.SingleLine = true;
        options.TimestampFormat = "HH:mm:ss ";
    }));
    services.AddDataProtection().UseEphemeralDataProtectionProvider();
    services.AddDbContext<CivicVoiceDbContext>(options =>
        options.UseSqlServer(mvcConnection!, sql => sql.MigrationsAssembly("CivicVoice.Infrastructure")));
    services.AddCivicVoiceIdentity();
    services.AddDbContext<DepartmentDbContext>(options => options.UseSqlServer(departmentConnection));
    services.AddScoped<IDepartmentAssignmentStore, DepartmentAssignmentStore>();
    services.AddScoped<UserAdminService>();
    services.AddScoped<UserAdminConsole>();

    await using var provider = services.BuildServiceProvider(validateScopes: true);
    await using var scope = provider.CreateAsyncScope();
    var console = scope.ServiceProvider.GetRequiredService<UserAdminConsole>();
    await console.RunAsync(CancellationToken.None);
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine(
        $"ERROR: Tool startup failed ({exception.GetType().Name}); sensitive diagnostic details were omitted.");
    return 1;
}
