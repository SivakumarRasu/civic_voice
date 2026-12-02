using System.Data;
using CivicVoice.Department.API.Data;
using CivicVoice.Department.API.Entities;
using Microsoft.EntityFrameworkCore;

namespace CivicVoice.UserAdmin;

public sealed record DepartmentOption(int Id, string Name);

public interface IDepartmentAssignmentStore
{
    Task<IReadOnlyList<DepartmentOption>> GetActiveDepartmentsAsync(CancellationToken cancellationToken);
    Task AssignOfficerAsync(string officerId, int departmentId, CancellationToken cancellationToken);
}

public sealed class DepartmentAssignmentStore(DepartmentDbContext db) : IDepartmentAssignmentStore
{
    public async Task<IReadOnlyList<DepartmentOption>> GetActiveDepartmentsAsync(
        CancellationToken cancellationToken)
    {
        return await db.Departments
            .AsNoTracking()
            .Where(department => department.IsActive)
            .OrderBy(department => department.Name)
            .Select(department => new DepartmentOption(department.Id, department.Name))
            .ToListAsync(cancellationToken);
    }

    public async Task AssignOfficerAsync(
        string officerId,
        int departmentId,
        CancellationToken cancellationToken)
    {
        if (!db.Database.IsRelational())
        {
            await AssignWithinTransactionAsync(officerId, departmentId, cancellationToken);
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        try
        {
            await AssignWithinTransactionAsync(officerId, departmentId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private async Task AssignWithinTransactionAsync(
        string officerId,
        int departmentId,
        CancellationToken cancellationToken)
    {
        var departmentExists = await db.Departments
            .AnyAsync(department => department.Id == departmentId && department.IsActive, cancellationToken);
        if (!departmentExists)
        {
            throw new UserAdminException("The selected active department was not found.");
        }

        var assignment = await db.OfficerDepartments.SingleOrDefaultAsync(
            item => item.OfficerId == officerId && item.DepartmentId == departmentId,
            cancellationToken);
        if (assignment is { IsActive: true })
        {
            throw new UserAdminException("This officer is already assigned to the selected department.");
        }

        if (assignment is null)
        {
            db.OfficerDepartments.Add(new OfficerDepartmentRecord
            {
                OfficerId = officerId,
                DepartmentId = departmentId,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });
        }
        else
        {
            assignment.IsActive = true;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            var assignmentNowExists = await db.OfficerDepartments.AnyAsync(
                item => item.OfficerId == officerId &&
                        item.DepartmentId == departmentId &&
                        item.IsActive,
                cancellationToken);
            if (assignmentNowExists)
            {
                throw new UserAdminException("This officer was assigned to the selected department concurrently.");
            }

            throw;
        }
    }
}

public sealed class UserAdminException(string message) : Exception(message);
