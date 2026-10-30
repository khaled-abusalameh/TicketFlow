using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TicketFlow.Infrastructure.Migrations;

/// <inheritdoc />
public partial class RotatingSessions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Users",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                DisplayName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                PasswordHash = table.Column<string>(type: "varchar(512)", unicode: false, maxLength: 512, nullable: false),
                Role = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Users", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "RefreshFamilies",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RefreshFamilies", x => x.Id);
                table.ForeignKey(
                    name: "FK_RefreshFamilies_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "RefreshCredentials",
            columns: table => new
            {
                Hash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                FamilyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ConsumedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                ReplacedByHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RefreshCredentials", x => x.Hash);
                table.ForeignKey(
                    name: "FK_RefreshCredentials_RefreshFamilies_FamilyId",
                    column: x => x.FamilyId,
                    principalTable: "RefreshFamilies",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_RefreshCredentials_FamilyId",
            table: "RefreshCredentials",
            column: "FamilyId");

        migrationBuilder.CreateIndex(
            name: "IX_RefreshFamilies_ExpiresAt",
            table: "RefreshFamilies",
            column: "ExpiresAt");

        migrationBuilder.CreateIndex(
            name: "IX_RefreshFamilies_UserId",
            table: "RefreshFamilies",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_Users_Email",
            table: "Users",
            column: "Email",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RefreshCredentials");

        migrationBuilder.DropTable(
            name: "RefreshFamilies");

        migrationBuilder.DropTable(
            name: "Users");
    }
}
