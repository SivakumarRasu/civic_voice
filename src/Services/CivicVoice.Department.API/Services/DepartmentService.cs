using System.Text.Json;
using CivicVoice.Department.API.Data;
using CivicVoice.Department.API.Entities;
using CivicVoice.Department.API.Models;
using CivicVoice.Shared.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

namespace CivicVoice.Department.API.Services;

public sealed class DepartmentService(DepartmentDbContext db, IDistributedCache cache)
{
    private static readonly DistributedCacheEntryOptions CatalogCacheOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
    };

    public async Task<IReadOnlyList<DepartmentResponse>> GetDepartmentsAsync(CancellationToken ct) =>
        await GetCachedAsync<IReadOnlyList<DepartmentResponse>>("departments:active", async () =>
            await db.Departments.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name)
                .Select(x => new DepartmentResponse(x.Id, x.Name, x.Email, x.IsActive)).ToListAsync(ct), ct);

    public async Task<DepartmentResponse?> GetDepartmentAsync(int id, CancellationToken ct) =>
        await db.Departments.AsNoTracking()
            .Where(x => x.Id == id && x.IsActive)
            .Select(x => new DepartmentResponse(x.Id, x.Name, x.Email, x.IsActive))
            .SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<DepartmentResponse>> GetOfficerDepartmentsAsync(
        string officerId, CancellationToken ct) =>
        await db.OfficerDepartments.AsNoTracking()
            .Where(x => x.OfficerId == officerId && x.IsActive && x.Department.IsActive)
            .OrderBy(x => x.Department.Name)
            .Select(x => new DepartmentResponse(
                x.Department.Id, x.Department.Name, x.Department.Email, x.Department.IsActive))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<CategoryResponse>> GetCategoriesAsync(CancellationToken ct) =>
        await GetCachedAsync<IReadOnlyList<CategoryResponse>>("categories:active", async () =>
            await db.Categories.AsNoTracking().Where(x => x.IsActive && x.Department.IsActive)
            .OrderBy(x => x.Name)
            .Select(x => new CategoryResponse(x.Id, x.Name, x.Description, x.DefaultSlaHours, x.DepartmentId))
            .ToListAsync(ct), ct);

    public async Task<IReadOnlyList<WardResponse>> GetWardsAsync(CancellationToken ct) =>
        await GetCachedAsync<IReadOnlyList<WardResponse>>("wards:active", async () =>
            await db.Wards.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name)
                .Select(x => new WardResponse(x.Id, x.Name, x.Area, x.Pincode)).ToListAsync(ct), ct);

    public async Task<CategoryRouteResponse> RouteAsync(RouteRequest request, CancellationToken ct)
    {
        var wardExists = await db.Wards.AnyAsync(x => x.Id == request.WardId && x.IsActive, ct);
        if (!wardExists)
        {
            throw new CivicVoiceApiException(422, "Invalid ward", "The selected ward does not exist.");
        }

        var category = await db.Categories.AsNoTracking()
            .Where(x => x.Id == request.CategoryId && x.IsActive && x.Department.IsActive)
            .Select(x => new { x.Id, x.DepartmentId, x.DefaultSlaHours })
            .SingleOrDefaultAsync(ct);
        if (category is null)
        {
            throw new CivicVoiceApiException(422, "Invalid category", "The selected category does not exist.");
        }

        if (category.DefaultSlaHours is < 1 or > 720)
        {
            throw new CivicVoiceApiException(500, "Invalid SLA policy", "The category has an invalid SLA policy.");
        }

        return new CategoryRouteResponse(category.Id, category.DepartmentId, request.WardId, category.DefaultSlaHours);
    }

    public async Task<DepartmentResponse> CreateDepartmentAsync(CreateDepartmentRequest request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        if (await db.Departments.AnyAsync(x => x.Name == name, ct))
        {
            throw new CivicVoiceApiException(409, "Department already exists", "A department with this name already exists.");
        }

        var entity = new DepartmentRecord { Name = name, Email = request.Email.Trim() };
        db.Departments.Add(entity);
        await db.SaveChangesAsync(ct);
        await cache.RemoveAsync("departments:active", ct);
        return new DepartmentResponse(entity.Id, entity.Name, entity.Email, entity.IsActive);
    }

    public async Task<CategoryResponse> CreateCategoryAsync(CreateCategoryRequest request, CancellationToken ct)
    {
        var departmentExists = await db.Departments.AnyAsync(x => x.Id == request.DepartmentId && x.IsActive, ct);
        if (!departmentExists)
        {
            throw new CivicVoiceApiException(422, "Invalid department", "The selected department does not exist.");
        }

        var name = request.Name.Trim();
        if (await db.Categories.AnyAsync(x => x.Name == name, ct))
        {
            throw new CivicVoiceApiException(409, "Category already exists", "A category with this name already exists.");
        }

        var entity = new CategoryRecord
        {
            Name = name,
            Description = request.Description?.Trim(),
            DefaultSlaHours = request.SlaHours,
            DepartmentId = request.DepartmentId
        };
        db.Categories.Add(entity);
        await db.SaveChangesAsync(ct);
        await cache.RemoveAsync("categories:active", ct);
        return new CategoryResponse(entity.Id, entity.Name, entity.Description, entity.DefaultSlaHours, entity.DepartmentId);
    }

    public async Task<WardResponse> CreateWardAsync(CreateWardRequest request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        if (await db.Wards.AnyAsync(x => x.Name == name, ct))
        {
            throw new CivicVoiceApiException(409, "Ward already exists", "A ward with this name already exists.");
        }

        var entity = new WardRecord { Name = name, Area = request.Area?.Trim(), Pincode = request.Pincode };
        db.Wards.Add(entity);
        await db.SaveChangesAsync(ct);
        await cache.RemoveAsync("wards:active", ct);
        return new WardResponse(entity.Id, entity.Name, entity.Area, entity.Pincode);
    }

    private async Task<T> GetCachedAsync<T>(
        string key, Func<Task<T>> load, CancellationToken ct) where T : class
    {
        var cached = await cache.GetStringAsync(key, ct);
        if (cached is not null)
        {
            return JsonSerializer.Deserialize<T>(cached)
                ?? throw new InvalidOperationException($"Cached catalog '{key}' contained invalid JSON.");
        }

        var value = await load();
        await cache.SetStringAsync(key, JsonSerializer.Serialize(value), CatalogCacheOptions, ct);
        return value;
    }

    public async Task RegisterOfficerAsync(int departmentId, string officerId, CancellationToken ct)
    {
        var departmentExists = await db.Departments.AnyAsync(x => x.Id == departmentId && x.IsActive, ct);
        if (!departmentExists)
        {
            throw new CivicVoiceApiException(404, "Department not found", "The requested department does not exist.");
        }

        var membership = await db.OfficerDepartments
            .SingleOrDefaultAsync(x => x.DepartmentId == departmentId && x.OfficerId == officerId, ct);
        if (membership is null)
        {
            db.OfficerDepartments.Add(new OfficerDepartmentRecord
            {
                DepartmentId = departmentId,
                OfficerId = officerId,
                CreatedAtUtc = DateTime.UtcNow
            });
        }
        else
        {
            membership.IsActive = true;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<AssignmentResponse> AssignAsync(CreateAssignmentRequest request, CancellationToken ct)
    {
        if (request.GrievanceId <= 0 || request.DepartmentId <= 0 || request.EventId == Guid.Empty)
        {
            throw new CivicVoiceApiException(422, "Invalid assignment",
                "Grievance and department IDs must be positive and an event ID cannot be empty.");
        }

        if (request.EventId is { } eventId)
        {
            var duplicate = await db.Assignments.AsNoTracking()
                .SingleOrDefaultAsync(x => x.EventId == eventId, ct);
            if (duplicate is not null)
            {
                return ToResponse(duplicate);
            }
        }

        var departmentExists = await db.Departments.AnyAsync(x => x.Id == request.DepartmentId && x.IsActive, ct);
        if (!departmentExists)
        {
            throw new CivicVoiceApiException(422, "Invalid department", "The selected department does not exist.");
        }

        if (!string.IsNullOrWhiteSpace(request.OfficerId))
        {
            var officerIsMember = await db.OfficerDepartments.AnyAsync(
                x => x.DepartmentId == request.DepartmentId && x.OfficerId == request.OfficerId && x.IsActive, ct);
            if (!officerIsMember)
            {
                throw new CivicVoiceApiException(422, "Invalid officer assignment",
                    "The officer is not an active member of the selected department.");
            }
        }

        var now = DateTime.UtcNow;
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct)
            : null;
        var previousAssignments = await db.Assignments
            .Where(x => x.GrievanceId == request.GrievanceId && x.IsActive)
            .ToListAsync(ct);
        foreach (var previous in previousAssignments)
        {
            previous.IsActive = false;
        }

        var assignment = new AssignmentRecord
        {
            EventId = request.EventId ?? Guid.NewGuid(),
            GrievanceId = request.GrievanceId,
            DepartmentId = request.DepartmentId,
            OfficerId = string.IsNullOrWhiteSpace(request.OfficerId) ? null : request.OfficerId,
            AssignedAtUtc = request.AssignedAtUtc?.ToUniversalTime() ?? now
        };
        db.Assignments.Add(assignment);
        await db.SaveChangesAsync(ct);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }
        return ToResponse(assignment);
    }

    public async Task CompleteAssignmentsAsync(GrievanceStatusChanged statusChanged, CancellationToken ct)
    {
        if (statusChanged.EventId == Guid.Empty || statusChanged.GrievanceId <= 0 ||
            !Enum.IsDefined(statusChanged.NewStatus))
        {
            throw new CivicVoiceApiException(422, "Invalid status event",
                "Status event identifiers and status values are invalid.");
        }

        if (statusChanged.NewStatus is not (GrievanceStatusCode.Resolved or GrievanceStatusCode.Rejected))
        {
            return;
        }

        var activeAssignments = await db.Assignments
            .Where(x => x.GrievanceId == statusChanged.GrievanceId && x.IsActive)
            .ToListAsync(ct);
        foreach (var assignment in activeAssignments)
        {
            assignment.IsActive = false;
        }

        if (activeAssignments.Count > 0)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<IReadOnlyList<AssignmentResponse>> GetDepartmentAssignmentsAsync(int departmentId, CancellationToken ct)
    {
        if (!await db.Departments.AnyAsync(x => x.Id == departmentId && x.IsActive, ct))
        {
            throw new CivicVoiceApiException(404, "Department not found", "The requested department does not exist.");
        }

        return await db.Assignments.AsNoTracking().Where(x => x.DepartmentId == departmentId)
            .OrderByDescending(x => x.AssignedAtUtc)
            .Select(x => new AssignmentResponse(x.Id, x.EventId, x.GrievanceId, x.DepartmentId,
                x.OfficerId, x.IsActive, x.AssignedAtUtc)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<AssignmentResponse>> GetGrievanceAssignmentsAsync(int grievanceId, CancellationToken ct) =>
        await db.Assignments.AsNoTracking().Where(x => x.GrievanceId == grievanceId && x.IsActive)
            .OrderByDescending(x => x.AssignedAtUtc)
            .Select(x => new AssignmentResponse(x.Id, x.EventId, x.GrievanceId, x.DepartmentId,
                x.OfficerId, x.IsActive, x.AssignedAtUtc)).ToListAsync(ct);

    public async Task<DepartmentWorkloadResponse> GetWorkloadAsync(int departmentId, CancellationToken ct)
    {
        if (!await db.Departments.AnyAsync(x => x.Id == departmentId && x.IsActive, ct))
        {
            throw new CivicVoiceApiException(404, "Department not found", "The requested department does not exist.");
        }

        var count = await db.Assignments.CountAsync(x => x.DepartmentId == departmentId && x.IsActive, ct);
        return new DepartmentWorkloadResponse(departmentId, count);
    }

    public Task<bool> IsOfficerInDepartmentAsync(string officerId, int departmentId, CancellationToken ct) =>
        db.OfficerDepartments.AnyAsync(
            x => x.OfficerId == officerId && x.DepartmentId == departmentId && x.IsActive, ct);

    private static AssignmentResponse ToResponse(AssignmentRecord record) =>
        new(record.Id, record.EventId, record.GrievanceId, record.DepartmentId,
            record.OfficerId, record.IsActive, record.AssignedAtUtc);
}
