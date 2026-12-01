using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CivicVoice.Status.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class UseExternalGrievanceIdsForSlaTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE TABLE [dbo].[SlaTracking_New]
                (
                    [GrievanceId] int NOT NULL,
                    [DepartmentId] int NOT NULL,
                    [CategoryId] int NOT NULL,
                    [CreatedAtUtc] datetime2 NOT NULL,
                    [DeadlineUtc] datetime2 NOT NULL,
                    [CurrentStatus] int NOT NULL,
                    [LastUpdatedAtUtc] datetime2 NOT NULL,
                    CONSTRAINT [PK_SlaTracking_New] PRIMARY KEY ([GrievanceId])
                );

                INSERT INTO [dbo].[SlaTracking_New]
                    ([GrievanceId], [DepartmentId], [CategoryId], [CreatedAtUtc],
                     [DeadlineUtc], [CurrentStatus], [LastUpdatedAtUtc])
                SELECT [GrievanceId], [DepartmentId], [CategoryId], [CreatedAtUtc],
                       [DeadlineUtc], [CurrentStatus], [LastUpdatedAtUtc]
                FROM [dbo].[SlaTracking];

                DROP TABLE [dbo].[SlaTracking];
                EXEC sp_rename N'dbo.SlaTracking_New', N'SlaTracking';

                CREATE INDEX [IX_SlaTracking_DeadlineUtc_CurrentStatus]
                    ON [dbo].[SlaTracking] ([DeadlineUtc], [CurrentStatus]);
                CREATE INDEX [IX_SlaTracking_Department_Deadline_Status]
                    ON [dbo].[SlaTracking] ([DepartmentId], [DeadlineUtc], [CurrentStatus]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE TABLE [dbo].[SlaTracking_Identity]
                (
                    [GrievanceId] int IDENTITY(1,1) NOT NULL,
                    [DepartmentId] int NOT NULL,
                    [CategoryId] int NOT NULL,
                    [CreatedAtUtc] datetime2 NOT NULL,
                    [DeadlineUtc] datetime2 NOT NULL,
                    [CurrentStatus] int NOT NULL,
                    [LastUpdatedAtUtc] datetime2 NOT NULL,
                    CONSTRAINT [PK_SlaTracking_Identity] PRIMARY KEY ([GrievanceId])
                );

                SET IDENTITY_INSERT [dbo].[SlaTracking_Identity] ON;
                INSERT INTO [dbo].[SlaTracking_Identity]
                    ([GrievanceId], [DepartmentId], [CategoryId], [CreatedAtUtc],
                     [DeadlineUtc], [CurrentStatus], [LastUpdatedAtUtc])
                SELECT [GrievanceId], [DepartmentId], [CategoryId], [CreatedAtUtc],
                       [DeadlineUtc], [CurrentStatus], [LastUpdatedAtUtc]
                FROM [dbo].[SlaTracking];
                SET IDENTITY_INSERT [dbo].[SlaTracking_Identity] OFF;

                DROP TABLE [dbo].[SlaTracking];
                EXEC sp_rename N'dbo.SlaTracking_Identity', N'SlaTracking';

                CREATE INDEX [IX_SlaTracking_DeadlineUtc_CurrentStatus]
                    ON [dbo].[SlaTracking] ([DeadlineUtc], [CurrentStatus]);
                CREATE INDEX [IX_SlaTracking_Department_Deadline_Status]
                    ON [dbo].[SlaTracking] ([DepartmentId], [DeadlineUtc], [CurrentStatus]);
                """);
        }
    }
}
