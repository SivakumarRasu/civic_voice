using CivicVoice.Grievance.API.Entities;
using CivicVoice.Grievance.API.Models;
using CivicVoice.Grievance.API.Services;
using CivicVoice.Shared.Contracts;

namespace CivicVoice.Service.Tests;

public sealed class GrievanceServiceTests
{
    [Fact]
    public async Task CreateAsync_RoutesCategoryAndCalculatesSla()
    {
        await using var db = ServiceTestContexts.CreateGrievanceDb();
        var department = new FakeDepartmentApiClient(new CategoryRouteResponse(4, 2, 1, 48));
        var service = new GrievanceService(db, department, new FakeBlobAttachmentStorage(), TimeProvider.System);

        var result = await service.CreateAsync(
            new CreateGrievanceRequest
            {
                WardId = 1,
                CategoryId = 4,
                Description = "A large pothole is damaging vehicles on the main road."
            },
            "citizen-42",
            CancellationToken.None);

        Assert.Equal(2, result.DepartmentId);
        Assert.Equal(48, (result.DueAtUtc - result.CreatedAtUtc).TotalHours);
        Assert.Equal(1, department.RouteCalls);
        Assert.Equal(2, db.Outbox.Count());
    }

    [Fact]
    public async Task CreateAsync_RejectsShortDescriptionBeforeRouting()
    {
        await using var db = ServiceTestContexts.CreateGrievanceDb();
        var department = new FakeDepartmentApiClient();
        var service = new GrievanceService(db, department, new FakeBlobAttachmentStorage(), TimeProvider.System);

        var error = await Assert.ThrowsAsync<CivicVoiceApiException>(() => service.CreateAsync(
            new CreateGrievanceRequest { WardId = 1, CategoryId = 1, Description = "short" },
            "citizen-42",
            CancellationToken.None));

        Assert.Equal(422, error.StatusCode);
        Assert.Equal(0, department.RouteCalls);
        Assert.Empty(db.Grievances);
    }

    [Fact]
    public async Task CreateAsync_RejectsInvalidSlaReturnedByDepartmentService()
    {
        await using var db = ServiceTestContexts.CreateGrievanceDb();
        var department = new FakeDepartmentApiClient(new CategoryRouteResponse(1, 1, 1, 721));
        var service = new GrievanceService(db, department, new FakeBlobAttachmentStorage(), TimeProvider.System);

        var error = await Assert.ThrowsAsync<CivicVoiceApiException>(() => service.CreateAsync(
            new CreateGrievanceRequest { WardId = 1, CategoryId = 1, Description = "Water is leaking into the street." },
            "citizen-42",
            CancellationToken.None));

        Assert.Equal(503, error.StatusCode);
        Assert.Empty(db.Grievances);
    }

    [Fact]
    public async Task CreateAsync_RejectsPhotographNotOwnedByCitizen()
    {
        await using var db = ServiceTestContexts.CreateGrievanceDb();
        var storage = new FakeBlobAttachmentStorage { Owned = false };
        var service = new GrievanceService(
            db, new FakeDepartmentApiClient(new CategoryRouteResponse(1, 1, 1, 24)),
            storage, TimeProvider.System);

        var error = await Assert.ThrowsAsync<CivicVoiceApiException>(() => service.CreateAsync(
            new CreateGrievanceRequest
            {
                WardId = 1,
                CategoryId = 1,
                Description = "A damaged streetlight is making the crossing unsafe.",
                Photograph = new PhotographMetadataRequest
                {
                    FileName = "photo.jpg",
                    ContentType = "image/jpeg",
                    SizeBytes = 20,
                    StorageKey = "complaints/opaque/photo.jpg"
                }
            },
            "citizen-42",
            CancellationToken.None));

        Assert.Equal(422, error.StatusCode);
        Assert.Empty(db.Grievances);
    }

    [Theory]
    [InlineData(GrievanceStatusCode.Submitted, GrievanceStatusCode.Assigned, true)]
    [InlineData(GrievanceStatusCode.Assigned, GrievanceStatusCode.InProgress, true)]
    [InlineData(GrievanceStatusCode.InProgress, GrievanceStatusCode.Resolved, true)]
    [InlineData(GrievanceStatusCode.Submitted, GrievanceStatusCode.Resolved, false)]
    [InlineData(GrievanceStatusCode.Resolved, GrievanceStatusCode.InProgress, false)]
    public void IsValidTransition_EnforcesM1Lifecycle(
        GrievanceStatusCode from, GrievanceStatusCode to, bool expected) =>
        Assert.Equal(expected, GrievanceService.IsValidTransition(from, to));

    [Fact]
    public async Task SearchAsync_AppliesStatusFilterAndPagination()
    {
        await using var db = ServiceTestContexts.CreateGrievanceDb();
        db.Grievances.AddRange(Enumerable.Range(1, 5).Select(index => new GrievanceRecord
        {
            CitizenId = "citizen-42",
            WardId = 1,
            CategoryId = 1,
            DepartmentId = 1,
            Description = $"Grievance number {index} about street maintenance.",
            Status = GrievanceStatusCode.InProgress,
            CreatedAtUtc = DateTime.UtcNow.AddMinutes(-index),
            DueAtUtc = DateTime.UtcNow.AddDays(1)
        }));
        await db.SaveChangesAsync();
        var service = new GrievanceService(
            db, new FakeDepartmentApiClient(), new FakeBlobAttachmentStorage(), TimeProvider.System);

        var page = await service.SearchAsync(
            new GrievanceListQuery { Page = 2, PageSize = 2, Status = GrievanceStatusCode.InProgress },
            null,
            CancellationToken.None);

        Assert.Equal(5, page.TotalCount);
        Assert.Equal(2, page.Items.Count);
        Assert.Equal(3, page.TotalPages);
    }

    [Fact]
    public async Task SearchAsync_RejectsUnknownStatusValue()
    {
        await using var db = ServiceTestContexts.CreateGrievanceDb();
        var service = new GrievanceService(db, new FakeDepartmentApiClient(),
            new FakeBlobAttachmentStorage(), TimeProvider.System);

        var error = await Assert.ThrowsAsync<CivicVoiceApiException>(() => service.SearchAsync(
            new GrievanceListQuery { Status = (GrievanceStatusCode)999 }, null, CancellationToken.None));

        Assert.Equal(422, error.StatusCode);
    }

    [Fact]
    public async Task SubmitFeedback_RequiresResolvedOwnedGrievanceAndPreventsDuplicates()
    {
        await using var db = ServiceTestContexts.CreateGrievanceDb();
        var grievance = new GrievanceRecord
        {
            CitizenId = "citizen-42",
            WardId = 1,
            CategoryId = 1,
            DepartmentId = 1,
            Description = "The road surface is broken near the school entrance.",
            Status = GrievanceStatusCode.InProgress,
            CreatedAtUtc = DateTime.UtcNow.AddDays(-2),
            DueAtUtc = DateTime.UtcNow.AddDays(-1)
        };
        db.Grievances.Add(grievance);
        await db.SaveChangesAsync();
        var service = new GrievanceService(db, new FakeDepartmentApiClient(),
            new FakeBlobAttachmentStorage(), TimeProvider.System);

        var unresolved = await Assert.ThrowsAsync<CivicVoiceApiException>(() =>
            service.SubmitFeedbackAsync(grievance.Id, "citizen-42", 5, null, CancellationToken.None));
        Assert.Equal(409, unresolved.StatusCode);

        grievance.Status = GrievanceStatusCode.Resolved;
        await db.SaveChangesAsync();
        var feedback = await service.SubmitFeedbackAsync(
            grievance.Id, "citizen-42", 5, "  Thank you  ", CancellationToken.None);
        Assert.Equal("Thank you", feedback.Comments);

        var duplicate = await Assert.ThrowsAsync<CivicVoiceApiException>(() =>
            service.SubmitFeedbackAsync(grievance.Id, "citizen-42", 4, null, CancellationToken.None));
        Assert.Equal(409, duplicate.StatusCode);
    }

    [Fact]
    public async Task SubmitFeedback_RejectsAnotherCitizensGrievance()
    {
        await using var db = ServiceTestContexts.CreateGrievanceDb();
        db.Grievances.Add(new GrievanceRecord
        {
            CitizenId = "citizen-owner",
            WardId = 1,
            CategoryId = 1,
            DepartmentId = 1,
            Description = "A streetlight is broken by the pedestrian crossing.",
            Status = GrievanceStatusCode.Resolved,
            CreatedAtUtc = DateTime.UtcNow.AddDays(-2),
            DueAtUtc = DateTime.UtcNow.AddDays(-1)
        });
        await db.SaveChangesAsync();
        var service = new GrievanceService(db, new FakeDepartmentApiClient(),
            new FakeBlobAttachmentStorage(), TimeProvider.System);

        var error = await Assert.ThrowsAsync<CivicVoiceApiException>(() =>
            service.SubmitFeedbackAsync(1, "other-citizen", 5, null, CancellationToken.None));

        Assert.Equal(403, error.StatusCode);
    }

    [Fact]
    public async Task UpdateStatus_RejectsStaleVersionAndInvalidTransitions()
    {
        await using var db = ServiceTestContexts.CreateGrievanceDb();
        var grievance = new GrievanceRecord
        {
            CitizenId = "citizen-owner",
            WardId = 1,
            CategoryId = 1,
            DepartmentId = 1,
            Description = "A drainage cover has collapsed outside the library.",
            Status = GrievanceStatusCode.Submitted,
            CreatedAtUtc = DateTime.UtcNow.AddHours(-1),
            DueAtUtc = DateTime.UtcNow.AddHours(23),
            RowVersion = [1, 2, 3]
        };
        db.Grievances.Add(grievance);
        await db.SaveChangesAsync();
        var service = new GrievanceService(db, new FakeDepartmentApiClient(),
            new FakeBlobAttachmentStorage(), TimeProvider.System);

        var error = await Assert.ThrowsAsync<CivicVoiceApiException>(() =>
            service.UpdateStatusAsync(1, GrievanceStatusCode.Resolved, "officer", "officer",
                grievance.RowVersion, CancellationToken.None));

        Assert.Equal(409, error.StatusCode);
    }

    [Fact]
    public async Task UpdateStatus_ChangesStateAndPersistsOutboxEvent()
    {
        await using var db = ServiceTestContexts.CreateGrievanceDb();
        var grievance = new GrievanceRecord
        {
            CitizenId = "citizen-owner",
            WardId = 1,
            CategoryId = 1,
            DepartmentId = 1,
            Description = "A damaged sidewalk creates a hazard for pedestrians.",
            Status = GrievanceStatusCode.Assigned,
            CreatedAtUtc = DateTime.UtcNow.AddHours(-1),
            DueAtUtc = DateTime.UtcNow.AddHours(23),
            RowVersion = [1, 2, 3]
        };
        db.Grievances.Add(grievance);
        await db.SaveChangesAsync();
        var expectedVersion = grievance.RowVersion.ToArray();
        var service = new GrievanceService(db, new FakeDepartmentApiClient(),
            new FakeBlobAttachmentStorage(), TimeProvider.System);

        var updated = await service.UpdateStatusAsync(
            grievance.Id, GrievanceStatusCode.InProgress, "officer", "officer",
            expectedVersion, CancellationToken.None);

        Assert.Equal(GrievanceStatusCode.InProgress, updated.Status);
        Assert.Single(db.Outbox);
    }
}
