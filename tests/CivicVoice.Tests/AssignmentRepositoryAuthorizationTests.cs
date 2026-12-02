using CivicVoice.Domain.Entities;
using CivicVoice.Infrastructure.Data;
using CivicVoice.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using DomainDepartment = global::CivicVoice.Domain.Entities.Department;

namespace CivicVoice.Tests;

public class AssignmentRepositoryAuthorizationTests
{
    [Fact]
    public async Task OfficerAccess_UsesLatestAssignmentAndPreservesHistory()
    {
        var options = new DbContextOptionsBuilder<CivicVoiceDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new CivicVoiceDbContext(options);

        var department = new DomainDepartment { DepartmentId = 1, Name = "Roads", Email = "roads@example.test" };
        var ward = new Ward { WardId = 1, Name = "Central" };
        var category = new Category
        {
            CategoryId = 1,
            Name = "Pothole",
            DepartmentId = department.DepartmentId,
            Department = department
        };
        var grievance = new Grievance
        {
            GrievanceId = 42,
            CitizenId = "citizen-1",
            WardId = ward.WardId,
            Ward = ward,
            CategoryId = category.CategoryId,
            Category = category,
            Description = "A pothole needs repair."
        };
        db.Assignments.AddRange(
            new Assignment
            {
                AssignmentId = 1,
                GrievanceId = grievance.GrievanceId,
                Grievance = grievance,
                DepartmentId = department.DepartmentId,
                Department = department,
                OfficerId = "former-officer",
                AssignedAt = DateTime.UtcNow.AddDays(-1)
            },
            new Assignment
            {
                AssignmentId = 2,
                GrievanceId = grievance.GrievanceId,
                Grievance = grievance,
                DepartmentId = department.DepartmentId,
                Department = department,
                OfficerId = "current-officer",
                AssignedAt = DateTime.UtcNow
            });
        await db.SaveChangesAsync();

        var repository = new AssignmentRepository(db);

        Assert.False(await repository.IsAssignedToOfficerAsync(42, "former-officer"));
        Assert.True(await repository.IsAssignedToOfficerAsync(42, "current-officer"));
        Assert.Empty(await repository.GetByOfficerIdAsync("former-officer"));
        Assert.Single(await repository.GetByOfficerIdAsync("current-officer"));
    }
}
