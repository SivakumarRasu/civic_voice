using CivicVoice.Department.API.Data;
using CivicVoice.Department.API.Entities;
using CivicVoice.Infrastructure.Data;
using CivicVoice.Infrastructure.Identity;
using CivicVoice.UserAdmin;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CivicVoice.Tests;

public sealed class UserAdminTests
{
    private const string ValidPassword = "StrongPassword123!";

    [Fact]
    public void ProductionConnectionValidator_AcceptsOnlyExpectedEncryptedDatabases()
    {
        var good = ConnectionString(ProductionConnectionValidator.ExpectedServer, "CivicVoiceDb");
        ProductionConnectionValidator.Validate(good, "CivicVoiceDb", "mvc");
        var department = ConnectionString(
            ProductionConnectionValidator.ExpectedServer,
            "CivicVoiceDepartmentDB");
        ProductionConnectionValidator.Validate(department, "CivicVoiceDepartmentDB", "department");

        Assert.Throws<InvalidOperationException>(() =>
            ProductionConnectionValidator.Validate(
                ConnectionString("localhost", "CivicVoiceDb"),
                "CivicVoiceDb",
                "mvc"));
        Assert.Throws<InvalidOperationException>(() =>
            ProductionConnectionValidator.Validate(good, "OtherDatabase", "mvc"));
        Assert.Throws<InvalidOperationException>(() =>
            ProductionConnectionValidator.Validate(
                ConnectionString(ProductionConnectionValidator.ExpectedServer, "CivicVoiceDb", encrypt: false),
                "CivicVoiceDb",
                "mvc"));
        Assert.Throws<InvalidOperationException>(() =>
            ProductionConnectionValidator.Validate(
                ConnectionString(ProductionConnectionValidator.ExpectedServer, "CivicVoiceDb", trustServerCertificate: true),
                "CivicVoiceDb",
                "mvc"));
    }

    [Fact]
    public async Task CreateCommissioner_RejectsPasswordMismatchAndDuplicateEmail()
    {
        await using var host = await UserAdminTestHost.CreateAsync();
        await host.InitializeRolesAsync();

        await Assert.ThrowsAsync<UserAdminException>(() => host.Service.CreateCommissionerAsync(
            "commissioner@example.test",
            ValidPassword,
            "DifferentPassword123!",
            true,
            CancellationToken.None));

        Assert.Null(await host.UserManager.FindByEmailAsync("commissioner@example.test"));
        await Assert.ThrowsAsync<UserAdminException>(() => host.Service.CreateCommissionerAsync(
            "commissioner@example.test",
            ValidPassword,
            ValidPassword,
            false,
            CancellationToken.None));
        Assert.Null(await host.UserManager.FindByEmailAsync("commissioner@example.test"));

        await host.Service.CreateCommissionerAsync(
            "commissioner@example.test",
            ValidPassword,
            ValidPassword,
            true,
            CancellationToken.None);
        await Assert.ThrowsAsync<UserAdminException>(() => host.Service.CreateCommissionerAsync(
            "commissioner@example.test",
            ValidPassword,
            ValidPassword,
            true,
            CancellationToken.None));

        var commissioner = await host.UserManager.FindByEmailAsync("commissioner@example.test");
        Assert.NotNull(commissioner);
        Assert.Contains(CivicVoiceRoles.Commissioner, await host.UserManager.GetRolesAsync(commissioner));
    }

    [Fact]
    public async Task OfficerAssignment_RequiresOfficerRoleAndPreventsDuplicates()
    {
        await using var host = await UserAdminTestHost.CreateAsync();
        await host.InitializeRolesAsync();
        host.DepartmentDb.Departments.Add(new DepartmentRecord
        {
            Id = 17,
            Name = "Water",
            Email = "water@example.test"
        });
        await host.DepartmentDb.SaveChangesAsync();

        var citizen = new IdentityUser { UserName = "citizen@example.test", Email = "citizen@example.test" };
        Assert.True((await host.UserManager.CreateAsync(citizen, ValidPassword)).Succeeded);
        Assert.True((await host.UserManager.AddToRoleAsync(citizen, CivicVoiceRoles.Citizen)).Succeeded);
        await Assert.ThrowsAsync<UserAdminException>(() => host.Service.AssignOfficerToDepartmentAsync(
            citizen.Id,
            17,
            true,
            CancellationToken.None));
        Assert.Empty(await host.DepartmentDb.OfficerDepartments.ToListAsync());

        await host.Service.CreateOfficerAsync(
            "officer@example.test",
            ValidPassword,
            ValidPassword,
            true,
            CancellationToken.None);
        var officer = await host.UserManager.FindByEmailAsync("officer@example.test");
        Assert.NotNull(officer);
        await host.Service.AssignOfficerToDepartmentAsync(
            officer.Id,
            17,
            true,
            CancellationToken.None);
        await Assert.ThrowsAsync<UserAdminException>(() => host.Service.AssignOfficerToDepartmentAsync(
            officer.Id,
            17,
            true,
            CancellationToken.None));

        var assignment = await host.DepartmentDb.OfficerDepartments.SingleAsync();
        assignment.IsActive = false;
        await host.DepartmentDb.SaveChangesAsync();
        await host.Service.AssignOfficerToDepartmentAsync(
            officer.Id,
            17,
            true,
            CancellationToken.None);
        Assert.True((await host.DepartmentDb.OfficerDepartments.SingleAsync()).IsActive);
    }

    [Fact]
    public async Task PasswordReset_UsesIdentityTokenAndNewPasswordPolicy()
    {
        await using var host = await UserAdminTestHost.CreateAsync();
        await host.InitializeRolesAsync();
        await host.Service.CreateOfficerAsync(
            "officer@example.test",
            ValidPassword,
            ValidPassword,
            true,
            CancellationToken.None);
        var officer = await host.UserManager.FindByEmailAsync("officer@example.test");
        Assert.NotNull(officer);
        var previousStamp = officer.SecurityStamp;

        await host.Service.ResetPasswordAsync(
            officer.Id,
            "NewStrongPassword456!",
            "NewStrongPassword456!",
            true,
            CancellationToken.None);

        officer = await host.UserManager.FindByIdAsync(officer.Id);
        Assert.NotNull(officer);
        Assert.NotEqual(previousStamp, officer.SecurityStamp);
        Assert.True(await host.UserManager.CheckPasswordAsync(officer, "NewStrongPassword456!"));
        Assert.False(await host.UserManager.CheckPasswordAsync(officer, ValidPassword));

        await Assert.ThrowsAsync<UserAdminException>(() => host.Service.ResetPasswordAsync(
            officer.Id,
            "weak",
            "weak",
            true,
            CancellationToken.None));
    }

    [Fact]
    public async Task DeactivationBlocksLoginAndProtectsLastActiveCommissioner()
    {
        await using var host = await UserAdminTestHost.CreateAsync();
        await host.InitializeRolesAsync();
        await host.Service.CreateCommissionerAsync(
            "first@example.test",
            ValidPassword,
            ValidPassword,
            true,
            CancellationToken.None);
        var first = await host.UserManager.FindByEmailAsync("first@example.test");
        Assert.NotNull(first);

        await Assert.ThrowsAsync<UserAdminException>(() => host.Service.SetAccountActiveAsync(
            first.Id,
            active: false,
            confirmed: true,
            CancellationToken.None));

        await host.Service.CreateCommissionerAsync(
            "second@example.test",
            ValidPassword,
            ValidPassword,
            true,
            CancellationToken.None);
        await host.Service.SetAccountActiveAsync(
            first.Id,
            active: false,
            confirmed: true,
            CancellationToken.None);
        first = await host.UserManager.FindByIdAsync(first.Id);
        Assert.NotNull(first);
        Assert.True(await host.UserManager.IsLockedOutAsync(first));

        var signIn = host.Provider.GetRequiredService<SignInManager<IdentityUser>>();
        var result = await signIn.CheckPasswordSignInAsync(first, ValidPassword, lockoutOnFailure: false);
        Assert.Equal(SignInResult.LockedOut, result);

        var second = await host.UserManager.FindByEmailAsync("second@example.test");
        Assert.NotNull(second);
        await Assert.ThrowsAsync<UserAdminException>(() => host.Service.SetAccountActiveAsync(
            second.Id,
            active: false,
            confirmed: true,
            CancellationToken.None));
    }

    [Fact]
    public async Task UnlockDoesNotReactivateAnAdministrativelyDeactivatedAccount()
    {
        await using var host = await UserAdminTestHost.CreateAsync();
        await host.InitializeRolesAsync();
        await host.Service.CreateOfficerAsync(
            "officer@example.test",
            ValidPassword,
            ValidPassword,
            true,
            CancellationToken.None);
        var officer = await host.UserManager.FindByEmailAsync("officer@example.test");
        Assert.NotNull(officer);
        await host.Service.SetAccountActiveAsync(
            officer.Id,
            active: false,
            confirmed: true,
            CancellationToken.None);

        await Assert.ThrowsAsync<UserAdminException>(() => host.Service.UnlockUserAsync(
            officer.Id,
            true,
            CancellationToken.None));
        Assert.True(await host.UserManager.IsLockedOutAsync(officer));
    }

    private static string ConnectionString(
        string server,
        string database,
        bool encrypt = true,
        bool trustServerCertificate = false) =>
        $"Server=tcp:{server},1433;Initial Catalog={database};Encrypt={encrypt};TrustServerCertificate={trustServerCertificate}";

    private sealed class UserAdminTestHost : IAsyncDisposable
    {
        private readonly AsyncServiceScope _scope;

        private UserAdminTestHost(ServiceProvider provider, AsyncServiceScope scope)
        {
            Provider = provider;
            _scope = scope;
            Service = scope.ServiceProvider.GetRequiredService<UserAdminService>();
            UserManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            RoleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            DepartmentDb = scope.ServiceProvider.GetRequiredService<DepartmentDbContext>();
        }

        public ServiceProvider Provider { get; }
        public UserAdminService Service { get; }
        public UserManager<IdentityUser> UserManager { get; }
        public RoleManager<IdentityRole> RoleManager { get; }
        public DepartmentDbContext DepartmentDb { get; }

        public static async Task<UserAdminTestHost> CreateAsync()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddHttpContextAccessor();
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.AddDbContext<CivicVoiceDbContext>(options =>
                options.UseInMemoryDatabase($"mvc-{Guid.NewGuid():N}"));
            services.AddCivicVoiceIdentity();
            services.AddDbContext<DepartmentDbContext>(options =>
                options.UseInMemoryDatabase($"department-{Guid.NewGuid():N}"));
            services.AddScoped<IDepartmentAssignmentStore, DepartmentAssignmentStore>();
            services.AddScoped<UserAdminService>();
            services.AddAuthentication();

            var provider = services.BuildServiceProvider();
            var scope = provider.CreateAsyncScope();
            return await Task.FromResult(new UserAdminTestHost(provider, scope));
        }

        public async Task InitializeRolesAsync()
        {
            foreach (var role in CivicVoiceRoles.All)
            {
                var result = await RoleManager.CreateAsync(new IdentityRole(role));
                Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _scope.DisposeAsync();
            await Provider.DisposeAsync();
        }
    }
}
