using CivicVoice.Department.API.Data;
using CivicVoice.Grievance.API.Data;
using CivicVoice.Grievance.API.Services;
using CivicVoice.Shared.Contracts;
using CivicVoice.Status.API.Data;
using Microsoft.EntityFrameworkCore;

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
