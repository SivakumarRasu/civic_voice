using CivicVoice.Grievance.API.Entities;
using CivicVoice.Shared.Contracts;
using Microsoft.EntityFrameworkCore;

namespace CivicVoice.Grievance.API.Data;

public sealed class GrievanceDbContext(DbContextOptions<GrievanceDbContext> options) : DbContext(options)
{
    public DbSet<GrievanceRecord> Grievances => Set<GrievanceRecord>();
    public DbSet<GrievanceAttachmentRecord> Attachments => Set<GrievanceAttachmentRecord>();
    public DbSet<FeedbackRecord> Feedback => Set<FeedbackRecord>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GrievanceRecord>(entity =>
        {
            entity.ToTable("Grievances");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CitizenId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.Status).HasConversion<int>();
            entity.Property(x => x.CreatedAtUtc).HasColumnType("datetime2");
            entity.Property(x => x.DueAtUtc).HasColumnType("datetime2");
            entity.Property(x => x.RowVersion).IsRowVersion();
            entity.HasIndex(x => new { x.CitizenId, x.CreatedAtUtc }).HasDatabaseName("IX_Grievances_Citizen_Created");
            entity.HasIndex(x => new { x.DepartmentId, x.CreatedAtUtc }).HasDatabaseName("IX_Grievances_Department_Created");
            entity.HasIndex(x => new { x.Status, x.DueAtUtc }).HasDatabaseName("IX_Grievances_Status_Due");
            entity.HasIndex(x => new { x.CategoryId, x.Status }).HasDatabaseName("IX_Grievances_Category_Status");
            entity.HasIndex(x => x.WardId).HasDatabaseName("IX_Grievances_Ward");
        });

        modelBuilder.Entity<GrievanceAttachmentRecord>(entity =>
        {
            entity.ToTable("GrievanceAttachments");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.FileName).HasMaxLength(255).IsRequired();
            entity.Property(x => x.ContentType).HasMaxLength(100).IsRequired();
            entity.Property(x => x.StorageKey).HasMaxLength(500).IsRequired();
            entity.Property(x => x.CreatedAtUtc).HasColumnType("datetime2");
            entity.HasOne(x => x.Grievance).WithMany(x => x.Attachments)
                .HasForeignKey(x => x.GrievanceId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(x => new { x.GrievanceId, x.CreatedAtUtc });
            entity.HasIndex(x => x.StorageKey).IsUnique();
        });

        modelBuilder.Entity<FeedbackRecord>(entity =>
        {
            entity.ToTable("Feedback");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CitizenId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.Comments).HasMaxLength(1000);
            entity.Property(x => x.CreatedAtUtc).HasColumnType("datetime2");
            entity.HasOne(x => x.Grievance).WithMany(x => x.Feedback)
                .HasForeignKey(x => x.GrievanceId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.GrievanceId, x.CitizenId }).IsUnique()
                .HasDatabaseName("UX_Feedback_Grievance_Citizen");
        });

        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("OutboxMessages");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EventType).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Payload).HasMaxLength(4000).IsRequired();
            entity.Property(x => x.LastError).HasMaxLength(2000);
            entity.Property(x => x.CreatedAtUtc).HasColumnType("datetime2");
            entity.Property(x => x.ProcessedAtUtc).HasColumnType("datetime2");
            entity.Property(x => x.NextAttemptAtUtc).HasColumnType("datetime2");
            entity.HasIndex(x => new { x.ProcessedAtUtc, x.NextAttemptAtUtc, x.CreatedAtUtc });
        });
    }

    public async Task SeedDevelopmentDataAsync(CancellationToken cancellationToken = default)
    {
        if (await Grievances.AnyAsync(cancellationToken))
        {
            return;
        }

        var now = DateTime.UtcNow;
        var grievances = new[]
        {
            new GrievanceRecord
            {
                CitizenId = "development-citizen", WardId = 1, CategoryId = 1, DepartmentId = 1,
                Description = "Severe underground water pipeline leakage near Central Market.",
                Status = GrievanceStatusCode.Assigned, CreatedAtUtc = now.AddHours(-10), DueAtUtc = now.AddHours(14)
            },
            new GrievanceRecord
            {
                CitizenId = "development-citizen", WardId = 2, CategoryId = 4, DepartmentId = 2,
                Description = "Deep dangerous pothole on main avenue near industrial gate.",
                Status = GrievanceStatusCode.InProgress, CreatedAtUtc = now.AddDays(-3), DueAtUtc = now.AddDays(-1)
            },
            new GrievanceRecord
            {
                CitizenId = "development-citizen", WardId = 3, CategoryId = 5, DepartmentId = 3,
                Description = "Overflowing community garbage bin outside residential complex.",
                Status = GrievanceStatusCode.Resolved, CreatedAtUtc = now.AddHours(-30), DueAtUtc = now.AddHours(-6)
            }
        };

        Grievances.AddRange(grievances);
        await SaveChangesAsync(cancellationToken);

        foreach (var grievance in grievances)
        {
            var eventId = Guid.NewGuid();
            Outbox.Add(new OutboxMessage
            {
                Id = eventId,
                EventType = "GrievanceStatusChanged",
                Payload = System.Text.Json.JsonSerializer.Serialize(new GrievanceStatusChanged(
                    eventId, grievance.Id, grievance.DepartmentId, grievance.CategoryId,
                    null, grievance.Status, grievance.CreatedAtUtc, grievance.CreatedAtUtc,
                    grievance.CitizenId, grievance.DueAtUtc), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)),
                CreatedAtUtc = now
            });
            Outbox.Add(new OutboxMessage
            {
                Id = Guid.NewGuid(),
                EventType = "GrievanceAssignmentRequested",
                Payload = System.Text.Json.JsonSerializer.Serialize(new GrievanceAssignmentRequested(
                    Guid.NewGuid(), grievance.Id, grievance.DepartmentId, null, grievance.CreatedAtUtc),
                    new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)),
                CreatedAtUtc = now
            });
        }

        Feedback.Add(new FeedbackRecord
        {
            GrievanceId = grievances[2].Id,
            CitizenId = "development-citizen",
            Rating = 5,
            Comments = "The issue was resolved promptly.",
            CreatedAtUtc = now.AddHours(-12)
        });
        await SaveChangesAsync(cancellationToken);
    }
}
