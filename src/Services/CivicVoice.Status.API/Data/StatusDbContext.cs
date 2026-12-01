using CivicVoice.Shared.Contracts;
using CivicVoice.Status.API.Entities;
using Microsoft.EntityFrameworkCore;

namespace CivicVoice.Status.API.Data;

public sealed class StatusDbContext(DbContextOptions<StatusDbContext> options) : DbContext(options)
{
    public DbSet<StatusHistoryRecord> StatusHistory => Set<StatusHistoryRecord>();
    public DbSet<SlaTrackingRecord> SlaTracking => Set<SlaTrackingRecord>();
    public DbSet<EscalationHistoryRecord> EscalationHistory => Set<EscalationHistoryRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StatusHistoryRecord>(entity =>
        {
            entity.ToTable("StatusHistory");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.OldStatus).HasConversion<int?>();
            entity.Property(x => x.NewStatus).HasConversion<int>();
            entity.Property(x => x.ChangedBy).HasMaxLength(450).IsRequired();
            entity.Property(x => x.ChangedAtUtc).HasColumnType("datetime2");
            entity.HasIndex(x => x.EventId).IsUnique().HasDatabaseName("UX_StatusHistory_EventId");
            entity.HasIndex(x => new { x.GrievanceId, x.ChangedAtUtc });
            entity.HasIndex(x => new { x.DepartmentId, x.ChangedAtUtc });
        });

        modelBuilder.Entity<SlaTrackingRecord>(entity =>
        {
            entity.ToTable("SlaTracking");
            entity.HasKey(x => x.GrievanceId);
            entity.Property(x => x.GrievanceId).ValueGeneratedNever();
            entity.Property(x => x.CurrentStatus).HasConversion<int>();
            entity.Property(x => x.CreatedAtUtc).HasColumnType("datetime2");
            entity.Property(x => x.DeadlineUtc).HasColumnType("datetime2");
            entity.Property(x => x.LastUpdatedAtUtc).HasColumnType("datetime2");
            entity.HasIndex(x => new { x.DepartmentId, x.DeadlineUtc, x.CurrentStatus })
                .HasDatabaseName("IX_SlaTracking_Department_Deadline_Status");
            entity.HasIndex(x => new { x.DeadlineUtc, x.CurrentStatus });
        });

        modelBuilder.Entity<EscalationHistoryRecord>(entity =>
        {
            entity.ToTable("EscalationHistory");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
            entity.Property(x => x.EscalatedBy).HasMaxLength(450).IsRequired();
            entity.Property(x => x.EscalatedAtUtc).HasColumnType("datetime2");
            entity.HasIndex(x => x.EventId).IsUnique().HasDatabaseName("UX_Escalations_EventId");
            entity.HasIndex(x => new { x.GrievanceId, x.EscalatedAtUtc });
            entity.HasIndex(x => new { x.DepartmentId, x.EscalatedAtUtc });
        });
    }

    public async Task SeedDevelopmentDataAsync(CancellationToken cancellationToken = default)
    {
        const int developmentGrievanceId = 900001;
        if (await SlaTracking.AnyAsync(x => x.GrievanceId == developmentGrievanceId, cancellationToken))
        {
            return;
        }

        var now = DateTime.UtcNow;
        SlaTracking.Add(new SlaTrackingRecord
        {
            GrievanceId = developmentGrievanceId,
            DepartmentId = 2,
            CategoryId = 4,
            CreatedAtUtc = now.AddDays(-3),
            DeadlineUtc = now.AddDays(-1),
            CurrentStatus = GrievanceStatusCode.InProgress,
            LastUpdatedAtUtc = now.AddDays(-3)
        });
        await SaveChangesAsync(cancellationToken);
    }
}
