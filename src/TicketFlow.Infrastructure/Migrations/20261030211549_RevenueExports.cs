using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TicketFlow.Infrastructure.Migrations;

/// <inheritdoc />
public partial class RevenueExports : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ReportJobs",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OrganizerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FromUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UntilUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                Csv = table.Column<string>(type: "nvarchar(max)", nullable: true),
                Failure = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ReportJobs", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ReportJobs_OrganizerId_CreatedAt",
            table: "ReportJobs",
            columns: new[] { "OrganizerId", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_ReportJobs_Status_CreatedAt",
            table: "ReportJobs",
            columns: new[] { "Status", "CreatedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ReportJobs");
    }
}
