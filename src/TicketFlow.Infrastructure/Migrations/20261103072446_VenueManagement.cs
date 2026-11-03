using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TicketFlow.Infrastructure.Migrations;

/// <inheritdoc />
public partial class VenueManagement : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "CanManageVenues",
            table: "Users",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "IsAdministrator",
            table: "Users",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "ManagementAudit",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Action = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                Target = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ManagementAudit", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Venues",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Address = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                Active = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Venues", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Halls",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                VenueId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                Rows = table.Column<int>(type: "int", nullable: false),
                Columns = table.Column<int>(type: "int", nullable: false),
                Tier = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                Revision = table.Column<int>(type: "int", nullable: false),
                Active = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Halls", x => x.Id);
                table.CheckConstraint("CK_Halls_Layout", "[Rows] BETWEEN 1 AND 26 AND [Columns] BETWEEN 1 AND 40 AND [Revision] > 0");
                table.ForeignKey(
                    name: "FK_Halls_Venues_VenueId",
                    column: x => x.VenueId,
                    principalTable: "Venues",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "VenueMemberships",
            columns: table => new
            {
                VenueId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Permission = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VenueMemberships", x => new { x.VenueId, x.UserId });
                table.ForeignKey(
                    name: "FK_VenueMemberships_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_VenueMemberships_Venues_VenueId",
                    column: x => x.VenueId,
                    principalTable: "Venues",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "HallBookings",
            columns: table => new
            {
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                HallId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                HallRevision = table.Column<int>(type: "int", nullable: false),
                StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_HallBookings", x => x.EventId);
                table.CheckConstraint("CK_HallBookings_Interval", "[EndsAt] > [StartsAt]");
                table.ForeignKey(
                    name: "FK_HallBookings_Halls_HallId",
                    column: x => x.HallId,
                    principalTable: "Halls",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_HallBookings_HallId_StartsAt_EndsAt",
            table: "HallBookings",
            columns: new[] { "HallId", "StartsAt", "EndsAt" });

        migrationBuilder.CreateIndex(
            name: "IX_Halls_VenueId_Name",
            table: "Halls",
            columns: new[] { "VenueId", "Name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ManagementAudit_At",
            table: "ManagementAudit",
            column: "At");

        migrationBuilder.CreateIndex(
            name: "IX_VenueMemberships_UserId",
            table: "VenueMemberships",
            column: "UserId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "HallBookings");

        migrationBuilder.DropTable(
            name: "ManagementAudit");

        migrationBuilder.DropTable(
            name: "VenueMemberships");

        migrationBuilder.DropTable(
            name: "Halls");

        migrationBuilder.DropTable(
            name: "Venues");

        migrationBuilder.DropColumn(
            name: "CanManageVenues",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "IsAdministrator",
            table: "Users");
    }
}
