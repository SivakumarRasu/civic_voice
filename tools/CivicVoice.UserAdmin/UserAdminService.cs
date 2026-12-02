using System.Data;
using CivicVoice.Department.API.Data;
using CivicVoice.Infrastructure.Data;
using CivicVoice.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CivicVoice.UserAdmin;

public sealed record UserSummary(string Email, string Id, string Roles, string Status);

public sealed record UserDetails(
    string Email,
    string Id,
    IReadOnlyList<string> Roles,
    string Status,
    bool EmailConfirmed,
    string? PhoneNumber);

public sealed class UserAdminService(
    UserManager<IdentityUser> userManager,
    RoleManager<IdentityRole> roleManager,
    CivicVoiceDbContext mvcDb,
    IDepartmentAssignmentStore departmentStore,
    ILogger<UserAdminService> logger)
{
    private static readonly DateTimeOffset DeactivatedLockoutEnd = DateTimeOffset.MaxValue;

    public async Task<IReadOnlyList<UserSummary>> ListUsersAsync(CancellationToken cancellationToken)
    {
        var users = await userManager.Users
            .OrderBy(user => user.Email)
            .ToListAsync(cancellationToken);
        var summaries = new List<UserSummary>(users.Count);
        foreach (var user in users)
        {
            var roles = await userManager.GetRolesAsync(user);
            summaries.Add(new UserSummary(
                user.Email ?? "(no email)",
                user.Id,
                string.Join(", ", roles),
                await GetAccountStatusAsync(user)));
        }

        return summaries;
    }

    public async Task<UserDetails?> GetUserDetailsAsync(string userId, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return null;
        }

        var roles = await userManager.GetRolesAsync(user);
        return new UserDetails(
            user.Email ?? "(no email)",
            user.Id,
            roles.ToArray(),
            await GetAccountStatusAsync(user),
            user.EmailConfirmed,
            user.PhoneNumber);
    }

    public Task CreateCommissionerAsync(
        string email,
        string password,
        string passwordConfirmation,
        bool confirmed,
        CancellationToken cancellationToken) =>
        CreateUserAsync(email, password, passwordConfirmation, CivicVoiceRoles.Commissioner, confirmed, cancellationToken);

    public Task CreateOfficerAsync(
        string email,
        string password,
        string passwordConfirmation,
        bool confirmed,
        CancellationToken cancellationToken) =>
        CreateUserAsync(email, password, passwordConfirmation, CivicVoiceRoles.DepartmentOfficer, confirmed, cancellationToken);

    public async Task AssignOfficerToDepartmentAsync(
        string userId,
        int departmentId,
        bool confirmed,
        CancellationToken cancellationToken)
    {
        RequireConfirmation(confirmed);
        var officer = await userManager.FindByIdAsync(userId)
            ?? throw new UserAdminException("User not found.");
        var roles = await userManager.GetRolesAsync(officer);
        if (!roles.Contains(CivicVoiceRoles.DepartmentOfficer, StringComparer.Ordinal))
        {
            throw new UserAdminException("Only a user with the DepartmentOfficer role can be assigned to a department.");
        }

        logger.LogInformation("Administrative operation {Operation} requested for user ID {UserId}.",
            "AssignOfficerDepartment", officer.Id);
        await departmentStore.AssignOfficerAsync(officer.Id, departmentId, cancellationToken);
        logger.LogInformation("Administrative operation {Operation} succeeded for user ID {UserId}.",
            "AssignOfficerDepartment", officer.Id);
    }

    public async Task ResetPasswordAsync(
        string userId,
        string password,
        string passwordConfirmation,
        bool confirmed,
        CancellationToken cancellationToken)
    {
        RequireConfirmation(confirmed);
        RequirePasswordMatch(password, passwordConfirmation);
        var user = await userManager.FindByIdAsync(userId)
            ?? throw new UserAdminException("User not found.");
        logger.LogInformation("Administrative operation {Operation} requested for user ID {UserId}.",
            "ResetPassword", user.Id);

        await RunMvcWriteAsync(async () =>
        {
            var token = await userManager.GeneratePasswordResetTokenAsync(user);
            EnsureSucceeded(await userManager.ResetPasswordAsync(user, token, password));
            EnsureSucceeded(await userManager.UpdateSecurityStampAsync(user));
        }, cancellationToken);

        logger.LogInformation("Administrative operation {Operation} succeeded for user ID {UserId}.",
            "ResetPassword", user.Id);
    }

    public async Task SetAccountActiveAsync(
        string userId,
        bool active,
        bool confirmed,
        CancellationToken cancellationToken)
    {
        RequireConfirmation(confirmed);
        var user = await userManager.FindByIdAsync(userId)
            ?? throw new UserAdminException("User not found.");

        var operation = active ? "ActivateUser" : "DeactivateUser";
        logger.LogInformation("Administrative operation {Operation} requested for user ID {UserId}.",
            operation, user.Id);
        await RunMvcWriteAsync(async () =>
        {
            var roles = await userManager.GetRolesAsync(user);
            if (!active && roles.Contains(CivicVoiceRoles.Commissioner, StringComparer.Ordinal) &&
                await IsLastActiveCommissionerAsync(user))
            {
                throw new UserAdminException("The last active Commissioner cannot be deactivated.");
            }

            EnsureSucceeded(await userManager.SetLockoutEnabledAsync(user, true));
            EnsureSucceeded(await userManager.SetLockoutEndDateAsync(
                user,
                active ? null : DeactivatedLockoutEnd));
            EnsureSucceeded(await userManager.ResetAccessFailedCountAsync(user));
            EnsureSucceeded(await userManager.UpdateSecurityStampAsync(user));

            var isLockedOut = await userManager.IsLockedOutAsync(user);
            if (active == isLockedOut)
            {
                throw new UserAdminException(
                    active ? "The account remains locked after activation." : "Identity did not lock the deactivated account.");
            }
        }, cancellationToken, active ? IsolationLevel.ReadCommitted : IsolationLevel.Serializable);

        logger.LogInformation("Administrative operation {Operation} succeeded for user ID {UserId}.",
            operation, user.Id);
    }

    public async Task UnlockUserAsync(
        string userId,
        bool confirmed,
        CancellationToken cancellationToken)
    {
        RequireConfirmation(confirmed);
        var user = await userManager.FindByIdAsync(userId)
            ?? throw new UserAdminException("User not found.");
        var lockoutEnd = await userManager.GetLockoutEndDateAsync(user);
        if (lockoutEnd == DeactivatedLockoutEnd)
        {
            throw new UserAdminException("This account is deactivated. Use Activate instead of Unlock.");
        }

        if (!await userManager.IsLockedOutAsync(user))
        {
            throw new UserAdminException("This account is not currently locked.");
        }

        logger.LogInformation("Administrative operation {Operation} requested for user ID {UserId}.",
            "UnlockUser", user.Id);
        await RunMvcWriteAsync(async () =>
        {
            EnsureSucceeded(await userManager.SetLockoutEndDateAsync(user, null));
            EnsureSucceeded(await userManager.ResetAccessFailedCountAsync(user));
            EnsureSucceeded(await userManager.UpdateSecurityStampAsync(user));
        }, cancellationToken);
        logger.LogInformation("Administrative operation {Operation} succeeded for user ID {UserId}.",
            "UnlockUser", user.Id);
    }

    public Task<IReadOnlyList<DepartmentOption>> GetActiveDepartmentsAsync(CancellationToken cancellationToken) =>
        departmentStore.GetActiveDepartmentsAsync(cancellationToken);

    private async Task CreateUserAsync(
        string email,
        string password,
        string passwordConfirmation,
        string role,
        bool confirmed,
        CancellationToken cancellationToken)
    {
        RequireConfirmation(confirmed);
        RequirePasswordMatch(password, passwordConfirmation);
        email = email.Trim();
        if (!new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
        {
            throw new UserAdminException("Enter a valid email address.");
        }

        if (await userManager.FindByEmailAsync(email) is not null ||
            await userManager.FindByNameAsync(email) is not null)
        {
            throw new UserAdminException("An account with that email already exists.");
        }

        if (!await roleManager.RoleExistsAsync(role))
        {
            throw new UserAdminException($"The required '{role}' role is not initialized. No account was created.");
        }

        var user = new IdentityUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = false,
            LockoutEnabled = true
        };
        logger.LogInformation("Administrative operation {Operation} requested.",
            role == CivicVoiceRoles.Commissioner ? "CreateCommissioner" : "CreateOfficer");

        await RunMvcWriteAsync(async () =>
        {
            EnsureSucceeded(await userManager.CreateAsync(user, password));
            EnsureSucceeded(await userManager.AddToRoleAsync(user, role));
        }, cancellationToken);

        logger.LogInformation("Administrative operation {Operation} succeeded for user ID {UserId}.",
            role == CivicVoiceRoles.Commissioner ? "CreateCommissioner" : "CreateOfficer", user.Id);
    }

    private async Task<bool> IsLastActiveCommissionerAsync(IdentityUser target)
    {
        var commissioners = await userManager.GetUsersInRoleAsync(CivicVoiceRoles.Commissioner);
        var otherActiveCommissioners = 0;
        foreach (var commissioner in commissioners)
        {
            if (commissioner.Id != target.Id && await IsAccountActiveAsync(commissioner))
            {
                otherActiveCommissioners++;
            }
        }

        return otherActiveCommissioners == 0;
    }

    private async Task<bool> IsAccountActiveAsync(IdentityUser user)
    {
        var lockoutEnd = await userManager.GetLockoutEndDateAsync(user);
        return lockoutEnd != DeactivatedLockoutEnd && !await userManager.IsLockedOutAsync(user);
    }

    private async Task<string> GetAccountStatusAsync(IdentityUser user)
    {
        var lockoutEnd = await userManager.GetLockoutEndDateAsync(user);
        if (lockoutEnd == DeactivatedLockoutEnd)
        {
            return "Deactivated";
        }

        return await userManager.IsLockedOutAsync(user)
            ? $"Locked until {lockoutEnd:O}"
            : "Active";
    }

    private async Task RunMvcWriteAsync(
        Func<Task> operation,
        CancellationToken cancellationToken,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted)
    {
        if (!mvcDb.Database.IsRelational())
        {
            await operation();
            return;
        }

        await using var transaction = await mvcDb.Database.BeginTransactionAsync(isolationLevel, cancellationToken);
        try
        {
            await operation();
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static void RequireConfirmation(bool confirmed)
    {
        if (!confirmed)
        {
            throw new UserAdminException("No change was made; explicit confirmation is required.");
        }
    }

    private static void RequirePasswordMatch(string password, string confirmation)
    {
        if (string.IsNullOrEmpty(password) || !string.Equals(password, confirmation, StringComparison.Ordinal))
        {
            throw new UserAdminException("Passwords are required and must match.");
        }
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new UserAdminException(string.Join(" ", result.Errors.Select(error => error.Description)));
        }
    }
}
