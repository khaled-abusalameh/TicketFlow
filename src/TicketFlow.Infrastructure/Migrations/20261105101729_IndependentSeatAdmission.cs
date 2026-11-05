using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TicketFlow.Infrastructure.Migrations;

/// <inheritdoc />
public partial class IndependentSeatAdmission : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SeatAdmissions",
            columns: table => new
            {
                OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SeatId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RequestKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AdmittedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SeatAdmissions", x => new { x.OrderId, x.SeatId });
                table.ForeignKey(
                    name: "FK_SeatAdmissions_OrderSeats_OrderId_SeatId",
                    columns: x => new { x.OrderId, x.SeatId },
                    principalTable: "OrderSeats",
                    principalColumns: new[] { "OrderId", "SeatId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_SeatAdmissions_Users_ActorId",
                    column: x => x.ActorId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_SeatAdmissions_ActorId_RequestKey",
            table: "SeatAdmissions",
            columns: new[] { "ActorId", "RequestKey" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SeatAdmissions_AdmittedAt",
            table: "SeatAdmissions",
            column: "AdmittedAt");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "SeatAdmissions");
    }
}
