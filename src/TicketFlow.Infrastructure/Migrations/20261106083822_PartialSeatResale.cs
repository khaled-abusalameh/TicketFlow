using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TicketFlow.Infrastructure.Migrations;

/// <inheritdoc />
public partial class PartialSeatResale : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Orders_SeatId",
            table: "Orders");

        migrationBuilder.CreateIndex(
            name: "IX_Orders_SeatId",
            table: "Orders",
            column: "SeatId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Orders_SeatId",
            table: "Orders");

        migrationBuilder.CreateIndex(
            name: "IX_Orders_SeatId",
            table: "Orders",
            column: "SeatId",
            unique: true,
            filter: "[Status] = 1");
    }
}
