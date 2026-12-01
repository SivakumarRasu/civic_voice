using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CivicVoice.Status.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EscalationHistory",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrievanceId = table.Column<int>(type: "int", nullable: false),
                    DepartmentId = table.Column<int>(type: "int", nullable: false),
                    Level = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    EscalatedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    EscalatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EscalationHistory", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SlaTracking",
                columns: table => new
                {
                    GrievanceId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DepartmentId = table.Column<int>(type: "int", nullable: false),
                    CategoryId = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DeadlineUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CurrentStatus = table.Column<int>(type: "int", nullable: false),
                    LastUpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SlaTracking", x => x.GrievanceId);
                });

            migrationBuilder.CreateTable(
                name: "StatusHistory",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrievanceId = table.Column<int>(type: "int", nullable: false),
                    DepartmentId = table.Column<int>(type: "int", nullable: false),
                    CategoryId = table.Column<int>(type: "int", nullable: false),
                    OldStatus = table.Column<int>(type: "int", nullable: true),
                    NewStatus = table.Column<int>(type: "int", nullable: false),
                    ChangedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ChangedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StatusHistory", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EscalationHistory_DepartmentId_EscalatedAtUtc",
                table: "EscalationHistory",
                columns: new[] { "DepartmentId", "EscalatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_EscalationHistory_GrievanceId_EscalatedAtUtc",
                table: "EscalationHistory",
                columns: new[] { "GrievanceId", "EscalatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_Escalations_EventId",
                table: "EscalationHistory",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SlaTracking_DeadlineUtc_CurrentStatus",
                table: "SlaTracking",
                columns: new[] { "DeadlineUtc", "CurrentStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_SlaTracking_Department_Deadline_Status",
                table: "SlaTracking",
                columns: new[] { "DepartmentId", "DeadlineUtc", "CurrentStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_StatusHistory_DepartmentId_ChangedAtUtc",
                table: "StatusHistory",
                columns: new[] { "DepartmentId", "ChangedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_StatusHistory_GrievanceId_ChangedAtUtc",
                table: "StatusHistory",
                columns: new[] { "GrievanceId", "ChangedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_StatusHistory_EventId",
                table: "StatusHistory",
                column: "EventId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EscalationHistory");

            migrationBuilder.DropTable(
                name: "SlaTracking");

            migrationBuilder.DropTable(
                name: "StatusHistory");
        }
    }
}
