using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CivicVoice.Department.API.Data;

public sealed class DepartmentDbContextFactory : IDesignTimeDbContextFactory<DepartmentDbContext>
{
    public DepartmentDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DepartmentDatabase")
            ?? throw new InvalidOperationException("Set ConnectionStrings__DepartmentDatabase before running EF tooling.");
        var options = new DbContextOptionsBuilder<DepartmentDbContext>().UseSqlServer(connectionString).Options;
        return new DepartmentDbContext(options);
    }
}
