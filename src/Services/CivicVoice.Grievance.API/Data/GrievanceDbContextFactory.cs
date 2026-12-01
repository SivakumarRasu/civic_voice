using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CivicVoice.Grievance.API.Data;

public sealed class GrievanceDbContextFactory : IDesignTimeDbContextFactory<GrievanceDbContext>
{
    public GrievanceDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__GrievanceDatabase")
            ?? throw new InvalidOperationException("Set ConnectionStrings__GrievanceDatabase before running EF tooling.");
        var options = new DbContextOptionsBuilder<GrievanceDbContext>().UseSqlServer(connectionString).Options;
        return new GrievanceDbContext(options);
    }
}
