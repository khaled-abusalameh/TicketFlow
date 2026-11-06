using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TicketFlow.Infrastructure.Migrations;

/// <inheritdoc />
public partial class SeatCancellations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SeatCancellations",
            columns: table => new
            {
                SeatId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RequestKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                RefundAmount = table.Column<decimal>(type: "decimal(12,3)", precision: 12, scale: 3, nullable: false),
                Currency = table.Column<string>(type: "varchar(3)", unicode: false, maxLength: 3, nullable: false),
                PaymentReference = table.Column<string>(type: "varchar(120)", unicode: false, maxLength: 120, nullable: true),
                RefundReference = table.Column<string>(type: "varchar(120)", unicode: false, maxLength: 120, nullable: true),
                RequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                RetryAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                LeaseCleanupAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                Attempts = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SeatCancellations", x => new { x.OrderId, x.SeatId });
                table.ForeignKey(
                    name: "FK_SeatCancellations_OrderSeats_OrderId_SeatId",
                    columns: x => new { x.OrderId, x.SeatId },
                    principalTable: "OrderSeats",
                    principalColumns: new[] { "OrderId", "SeatId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_SeatCancellations_Users_ActorId",
                    column: x => x.ActorId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_SeatCancellations_ActorId_RequestKey",
            table: "SeatCancellations",
            columns: new[] { "ActorId", "RequestKey" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SeatCancellations_CompletedAt_RetryAt",
            table: "SeatCancellations",
            columns: new[] { "CompletedAt", "RetryAt" });

        migrationBuilder.CreateIndex(
            name: "IX_SeatCancellations_Id",
            table: "SeatCancellations",
            column: "Id",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "SeatCancellations");
    }
}
