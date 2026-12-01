using CivicVoice.Department.API.Entities;
using Microsoft.EntityFrameworkCore;

namespace CivicVoice.Department.API.Data;

public sealed class DepartmentDbContext(DbContextOptions<DepartmentDbContext> options) : DbContext(options)
{
    public DbSet<DepartmentRecord> Departments => Set<DepartmentRecord>();
    public DbSet<CategoryRecord> Categories => Set<CategoryRecord>();
    public DbSet<WardRecord> Wards => Set<WardRecord>();
    public DbSet<OfficerDepartmentRecord> OfficerDepartments => Set<OfficerDepartmentRecord>();
    public DbSet<AssignmentRecord> Assignments => Set<AssignmentRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DepartmentRecord>(entity =>
        {
            entity.ToTable("Departments");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(150).IsRequired();
            entity.Property(x => x.Email).HasMaxLength(200).IsRequired();
            entity.HasIndex(x => x.Name).IsUnique().HasDatabaseName("UX_Departments_Name");
        });

        modelBuilder.Entity<CategoryRecord>(entity =>
        {
            entity.ToTable("Categories");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(150).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(500);
            entity.HasOne(x => x.Department).WithMany(x => x.Categories)
                .HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => x.Name).IsUnique().HasDatabaseName("UX_Categories_Name");
            entity.HasIndex(x => new { x.DepartmentId, x.IsActive });
        });

        modelBuilder.Entity<WardRecord>(entity =>
        {
            entity.ToTable("Wards");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Area).HasMaxLength(200);
            entity.Property(x => x.Pincode).HasMaxLength(6);
            entity.HasIndex(x => x.Name).IsUnique().HasDatabaseName("UX_Wards_Name");
        });

        modelBuilder.Entity<OfficerDepartmentRecord>(entity =>
        {
            entity.ToTable("OfficerDepartments");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.OfficerId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.CreatedAtUtc).HasColumnType("datetime2");
            entity.HasOne(x => x.Department).WithMany()
                .HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.OfficerId, x.DepartmentId }).IsUnique();
            entity.HasIndex(x => new { x.DepartmentId, x.IsActive });
        });

        modelBuilder.Entity<AssignmentRecord>(entity =>
        {
            entity.ToTable("Assignments");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.OfficerId).HasMaxLength(450);
            entity.Property(x => x.AssignedAtUtc).HasColumnType("datetime2");
            entity.HasOne(x => x.Department).WithMany()
                .HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => x.EventId).IsUnique();
            entity.HasIndex(x => new { x.DepartmentId, x.IsActive, x.AssignedAtUtc });
            entity.HasIndex(x => new { x.GrievanceId, x.IsActive });
        });

    }

    public async Task SeedDevelopmentDataAsync(CancellationToken cancellationToken = default)
    {
        var departmentSeeds = new[]
        {
            new DepartmentRecord { Id = 1, Name = "Water Supply Department", Email = "water@civicvoice.local" },
            new DepartmentRecord { Id = 2, Name = "Roads & Infrastructure", Email = "roads@civicvoice.local" },
            new DepartmentRecord { Id = 3, Name = "Sanitation & Waste Management", Email = "sanitation@civicvoice.local" },
            new DepartmentRecord { Id = 4, Name = "Electrical & Street Lighting", Email = "electrical@civicvoice.local" },
            new DepartmentRecord { Id = 5, Name = "Drainage & Sewerage", Email = "drainage@civicvoice.local" }
        };
        var categorySeeds = new[]
        {
            new CategoryRecord { Id = 1, Name = "Water Leakage", DefaultSlaHours = 24, DepartmentId = 1 },
            new CategoryRecord { Id = 2, Name = "Water Supply Disruption", DefaultSlaHours = 12, DepartmentId = 1 },
            new CategoryRecord { Id = 3, Name = "Road Damage", DefaultSlaHours = 72, DepartmentId = 2 },
            new CategoryRecord { Id = 4, Name = "Pothole Repair", DefaultSlaHours = 48, DepartmentId = 2 },
            new CategoryRecord { Id = 5, Name = "Garbage Collection", DefaultSlaHours = 24, DepartmentId = 3 },
            new CategoryRecord { Id = 6, Name = "Public Toilet Maintenance", DefaultSlaHours = 12, DepartmentId = 3 },
            new CategoryRecord { Id = 7, Name = "Streetlight Failure", DefaultSlaHours = 48, DepartmentId = 4 },
            new CategoryRecord { Id = 8, Name = "Electrical Hazard", DefaultSlaHours = 6, DepartmentId = 4 },
            new CategoryRecord { Id = 9, Name = "Drainage Blockage", DefaultSlaHours = 24, DepartmentId = 5 },
            new CategoryRecord { Id = 10, Name = "Sewage Overflow", DefaultSlaHours = 12, DepartmentId = 5 }
        };
        var wardSeeds = new[]
        {
            new WardRecord { Id = 1, Name = "Ward 1 - Central", Area = "Central Market Area", Pincode = "500001" },
            new WardRecord { Id = 2, Name = "Ward 2 - North", Area = "Industrial Zone", Pincode = "500002" },
            new WardRecord { Id = 3, Name = "Ward 3 - South", Area = "Residential Colony", Pincode = "500003" },
            new WardRecord { Id = 4, Name = "Ward 4 - East", Area = "IT Park Area", Pincode = "500004" },
            new WardRecord { Id = 5, Name = "Ward 5 - West", Area = "Old City Area", Pincode = "500005" }
        };

        await using var transaction = Database.IsSqlServer()
            ? await Database.BeginTransactionAsync(cancellationToken)
            : null;
        try
        {
            var departmentIds = await Departments.Select(x => x.Id).ToHashSetAsync(cancellationToken);
            await SeedFixedIdsAsync(
                "Departments", Departments,
                departmentSeeds.Where(x => !departmentIds.Contains(x.Id)).ToArray(),
                cancellationToken);

            var categoryIds = await Categories.Select(x => x.Id).ToHashSetAsync(cancellationToken);
            await SeedFixedIdsAsync(
                "Categories", Categories,
                categorySeeds.Where(x => !categoryIds.Contains(x.Id)).ToArray(),
                cancellationToken);

            var wardIds = await Wards.Select(x => x.Id).ToHashSetAsync(cancellationToken);
            await SeedFixedIdsAsync(
                "Wards", Wards,
                wardSeeds.Where(x => !wardIds.Contains(x.Id)).ToArray(),
                cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }

            throw;
        }
    }

    private async Task SeedFixedIdsAsync<TEntity>(
        string tableName,
        DbSet<TEntity> set,
        IReadOnlyCollection<TEntity> seedRows,
        CancellationToken cancellationToken)
        where TEntity : class
    {
        if (seedRows.Count == 0)
        {
            return;
        }

        set.AddRange(seedRows);
        var usesSqlServer = Database.IsSqlServer();
        if (usesSqlServer)
        {
            await Database.ExecuteSqlRawAsync(
                GetIdentityInsertSql(tableName, enabled: true),
                cancellationToken);
        }

        try
        {
            await SaveChangesAsync(cancellationToken);
        }
        finally
        {
            if (usesSqlServer)
            {
                await Database.ExecuteSqlRawAsync(
                    GetIdentityInsertSql(tableName, enabled: false),
                    CancellationToken.None);
            }
        }
    }

    private static string GetIdentityInsertSql(string tableName, bool enabled) =>
        (tableName, enabled) switch
        {
            ("Departments", true) => "SET IDENTITY_INSERT [dbo].[Departments] ON",
            ("Departments", false) => "SET IDENTITY_INSERT [dbo].[Departments] OFF",
            ("Categories", true) => "SET IDENTITY_INSERT [dbo].[Categories] ON",
            ("Categories", false) => "SET IDENTITY_INSERT [dbo].[Categories] OFF",
            ("Wards", true) => "SET IDENTITY_INSERT [dbo].[Wards] ON",
            ("Wards", false) => "SET IDENTITY_INSERT [dbo].[Wards] OFF",
            _ => throw new ArgumentOutOfRangeException(nameof(tableName), tableName, "Unknown identity table.")
        };
}
