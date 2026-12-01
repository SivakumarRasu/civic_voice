using CivicVoice.Department.API.Models;
using CivicVoice.Department.API.Services;
using CivicVoice.Shared.Contracts;
using CivicVoice.Status.API.Models;
using CivicVoice.Status.API.Services;

namespace CivicVoice.Service.Tests;

public sealed class DepartmentAndStatusServiceTests
{
    [Fact]
    public async Task DevelopmentSeeds_AreIdempotentAndKeepCatalogIds()
    {
        await using var db = ServiceTestContexts.CreateDepartmentDb();

        await db.SeedDevelopmentDataAsync();
        await db.SeedDevelopmentDataAsync();

        Assert.Equal(5, db.Departments.Count());
        Assert.Equal("Roads & Infrastructure", (await db.Departments.FindAsync(2))!.Name);
        Assert.Equal(10, db.Categories.Count());
        Assert.Equal(2, (await db.Categories.FindAsync(4))!.DepartmentId);
        Assert.Equal(5, db.Wards.Count());
    }

    [Fact]
    public async Task RouteAsync_UsesCategoryDepartmentAndSlaPolicy()
    {
        await using var db = ServiceTestContexts.CreateDepartmentDb();
        await db.SeedDevelopmentDataAsync();
        var service = ServiceTestContexts.CreateDepartmentService(db);

        var route = await service.RouteAsync(
            new RouteRequest { CategoryId = 4, WardId = 2 }, CancellationToken.None);

        Assert.Equal(2, route.DepartmentId);
        Assert.Equal(48, route.SlaHours);
    }

    [Fact]
    public async Task RouteAsync_RejectsUnknownWardOrCategory()
    {
        await using var db = ServiceTestContexts.CreateDepartmentDb();
        await db.SeedDevelopmentDataAsync();
        var service = ServiceTestContexts.CreateDepartmentService(db);

        var wardError = await Assert.ThrowsAsync<CivicVoiceApiException>(() =>
            service.RouteAsync(new RouteRequest { CategoryId = 1, WardId = 999 }, CancellationToken.None));
        var categoryError = await Assert.ThrowsAsync<CivicVoiceApiException>(() =>
            service.RouteAsync(new RouteRequest { CategoryId = 999, WardId = 1 }, CancellationToken.None));

        Assert.Equal(422, wardError.StatusCode);
        Assert.Equal(422, categoryError.StatusCode);
    }

    [Fact]
    public async Task CatalogCache_IsInvalidatedAfterCatalogWrites()
    {
        await using var db = ServiceTestContexts.CreateDepartmentDb();
        await db.SeedDevelopmentDataAsync();
        var service = ServiceTestContexts.CreateDepartmentService(db);

        var original = await service.GetCategoriesAsync(CancellationToken.None);
        await service.CreateCategoryAsync(new CreateCategoryRequest
        {
            Name = "Cache invalidation check",
            DepartmentId = 1,
            SlaHours = 24
        }, CancellationToken.None);
        var updated = await service.GetCategoriesAsync(CancellationToken.None);

        Assert.DoesNotContain(original, category => category.Name == "Cache invalidation check");
        Assert.Contains(updated, category => category.Name == "Cache invalidation check");
    }

    [Fact]
    public async Task AssignAsync_RequiresOfficerMembershipAndIsIdempotent()
    {
        await using var db = ServiceTestContexts.CreateDepartmentDb();
        await db.SeedDevelopmentDataAsync();
        var service = ServiceTestContexts.CreateDepartmentService(db);
        await service.RegisterOfficerAsync(2, "officer-2", CancellationToken.None);
        var eventId = Guid.NewGuid();
        var request = new CreateAssignmentRequest
        {
            EventId = eventId,
            GrievanceId = 101,
            DepartmentId = 2,
            OfficerId = "officer-2"
        };

        var assignment = await service.AssignAsync(request, CancellationToken.None);
        var duplicate = await service.AssignAsync(request, CancellationToken.None);

        Assert.Equal(assignment.Id, duplicate.Id);
        Assert.Single(db.Assignments);
        Assert.Equal(1, (await service.GetWorkloadAsync(2, CancellationToken.None)).ActiveAssignments);

        var invalid = await Assert.ThrowsAsync<CivicVoiceApiException>(() => service.AssignAsync(
            new CreateAssignmentRequest { GrievanceId = 102, DepartmentId = 2, OfficerId = "unknown" },
            CancellationToken.None));
        Assert.Equal(422, invalid.StatusCode);
    }

    [Theory]
    [InlineData(GrievanceStatusCode.InProgress, true)]
    [InlineData(GrievanceStatusCode.Resolved, false)]
    [InlineData(GrievanceStatusCode.Rejected, false)]
    public async Task CompleteAssignmentsAsync_OnlyClosesFinalStatuses(
        GrievanceStatusCode status, bool expectedActive)
    {
        await using var db = ServiceTestContexts.CreateDepartmentDb();
        await db.SeedDevelopmentDataAsync();
        var service = ServiceTestContexts.CreateDepartmentService(db);
        await service.RegisterOfficerAsync(2, "officer-2", CancellationToken.None);
        await service.AssignAsync(new CreateAssignmentRequest
        {
            GrievanceId = 51,
            DepartmentId = 2,
            OfficerId = "officer-2"
        }, CancellationToken.None);

        await service.CompleteAssignmentsAsync(new GrievanceStatusChanged(
            Guid.NewGuid(), 51, 2, 4, GrievanceStatusCode.InProgress,
            status, DateTime.UtcNow.AddHours(-2), DateTime.UtcNow, "officer-2",
            DateTime.UtcNow.AddHours(22)), CancellationToken.None);

        Assert.Equal(expectedActive, db.Assignments.Single().IsActive);
        Assert.Equal(expectedActive ? 1 : 0,
            (await service.GetWorkloadAsync(2, CancellationToken.None)).ActiveAssignments);
    }

    [Fact]
    public async Task StatusEvents_AreIdempotentAndUpdateSlaProjection()
    {
        await using var db = ServiceTestContexts.CreateStatusDb();
        var service = new StatusService(db);
        var now = DateTime.UtcNow;
        var evt = new RecordStatusRequest
        {
            EventId = Guid.NewGuid(),
            GrievanceId = 51,
            DepartmentId = 2,
            CategoryId = 4,
            OldStatus = null,
            NewStatus = GrievanceStatusCode.Submitted,
            CreatedAtUtc = now.AddHours(-48),
            ChangedAtUtc = now.AddHours(-48),
            ChangedBy = "citizen-51",
            DueAtUtc = now.AddHours(-1)
        };

        await service.RecordAsync(evt, CancellationToken.None);
        await service.RecordAsync(evt, CancellationToken.None);

        Assert.Single(db.StatusHistory);
        var breaches = await service.GetBreachesAsync(null, now, CancellationToken.None);
        Assert.Single(breaches);
        Assert.Equal(2, breaches[0].DepartmentId);
        Assert.Equal(1, (await service.GetReportAsync(now, CancellationToken.None)).Single().Breached);
    }

    [Fact]
    public async Task SlaTracking_UsesExternallyAssignedGrievanceId_AndDevelopmentSeedIsIdempotent()
    {
        await using var db = ServiceTestContexts.CreateStatusDb();

        var property = db.Model.FindEntityType(typeof(CivicVoice.Status.API.Entities.SlaTrackingRecord))!
            .FindProperty(nameof(CivicVoice.Status.API.Entities.SlaTrackingRecord.GrievanceId))!;
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never, property.ValueGenerated);

        await db.SeedDevelopmentDataAsync();
        await db.SeedDevelopmentDataAsync();

        Assert.Single(db.SlaTracking);
        Assert.Equal(900001, db.SlaTracking.Single().GrievanceId);
    }

    [Fact]
    public async Task StatusEvents_RejectInvalidSlaDeadline()
    {
        await using var db = ServiceTestContexts.CreateStatusDb();
        var service = new StatusService(db);
        var now = DateTime.UtcNow;

        var error = await Assert.ThrowsAsync<CivicVoiceApiException>(() => service.RecordAsync(
            new RecordStatusRequest
            {
                EventId = Guid.NewGuid(),
                GrievanceId = 51,
                DepartmentId = 2,
                CategoryId = 4,
                NewStatus = GrievanceStatusCode.Submitted,
                CreatedAtUtc = now,
                ChangedAtUtc = now,
                ChangedBy = "citizen",
                DueAtUtc = now.AddHours(721)
            },
            CancellationToken.None));

        Assert.Equal(422, error.StatusCode);
        Assert.Empty(db.StatusHistory);
    }

    [Fact]
    public async Task EscalateAsync_OnlyEscalatesOpenBreaches()
    {
        await using var db = ServiceTestContexts.CreateStatusDb();
        await db.SeedDevelopmentDataAsync();
        var service = new StatusService(db);
        var now = DateTime.UtcNow;

        var escalated = await service.EscalateAsync(
            Guid.NewGuid(), 900001, "SLA breached", "commissioner-1", now, CancellationToken.None);
        Assert.Equal(1, escalated.Level);

        var error = await Assert.ThrowsAsync<CivicVoiceApiException>(() => service.EscalateAsync(
            Guid.NewGuid(), 1234, "Not present", "commissioner-1", now, CancellationToken.None));
        Assert.Equal(404, error.StatusCode);
    }
}
