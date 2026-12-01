using CivicVoice.Department.API.Data;
using CivicVoice.Department.API.Services;
using CivicVoice.Grievance.API.Data;
using CivicVoice.Grievance.API.Services;
using CivicVoice.Grievance.API.Models;
using CivicVoice.Shared.Contracts;
using CivicVoice.Status.API.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace CivicVoice.Service.Tests;

internal static class ServiceTestContexts
{
    public static GrievanceDbContext CreateGrievanceDb() =>
        new(new DbContextOptionsBuilder<GrievanceDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public static DepartmentDbContext CreateDepartmentDb() =>
        new(new DbContextOptionsBuilder<DepartmentDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public static StatusDbContext CreateStatusDb() =>
        new(new DbContextOptionsBuilder<StatusDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public static DepartmentService CreateDepartmentService(DepartmentDbContext db) =>
        new(db, new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));
}

internal sealed class FakeDepartmentApiClient(CategoryRouteResponse? route = null) : IDepartmentApiClient
{
    public int RouteCalls { get; private set; }
    public IReadOnlyList<AssignmentResponse> Assignments { get; set; } = [];
    public bool OfficerMembership { get; set; } = true;

    public Task<CategoryRouteResponse> RouteAsync(int categoryId, int wardId, CancellationToken ct)
    {
        RouteCalls++;
        return route is null
            ? Task.FromException<CategoryRouteResponse>(
                new InvalidOperationException("Unexpected routing call."))
            : Task.FromResult(route);
    }

    public Task<IReadOnlyList<AssignmentResponse>> GetAssignmentsAsync(int grievanceId, CancellationToken ct) =>
        Task.FromResult(Assignments);

    public Task<bool> IsOfficerInDepartmentAsync(string officerId, int departmentId, CancellationToken ct) =>
        Task.FromResult(OfficerMembership);
}

internal sealed class FakeBlobAttachmentStorage : IBlobAttachmentStorage
{
    public bool Owned { get; set; } = true;

    public Task<PhotographMetadataRequest> UploadAsync(IFormFile file, string ownerId, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<bool> IsOwnedAsync(PhotographMetadataRequest photo, string ownerId, CancellationToken ct) =>
        Task.FromResult(Owned);

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct) =>
        Task.FromResult<Stream?>(null);
}
