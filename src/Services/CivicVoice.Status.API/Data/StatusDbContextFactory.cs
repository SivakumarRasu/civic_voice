using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CivicVoice.Status.API.Data;

public sealed class StatusDbContextFactory : IDesignTimeDbContextFactory<StatusDbContext>
{
    public StatusDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__StatusDatabase")
            ?? throw new InvalidOperationException("Set ConnectionStrings__StatusDatabase before running EF tooling.");
        var options = new DbContextOptionsBuilder<StatusDbContext>().UseSqlServer(connectionString).Options;
        return new StatusDbContext(options);
    }
}
