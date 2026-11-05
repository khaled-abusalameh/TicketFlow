using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TicketFlow.Infrastructure.Migrations;

/// <inheritdoc />
public partial class GroupBookings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "SeatCount",
            table: "Orders",
            type: "int",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.CreateTable(
            name: "OrderSeats",
            columns: table => new
            {
                OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SeatId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                HoldId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Label = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                Tier = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                Amount = table.Column<decimal>(type: "decimal(12,3)", precision: 12, scale: 3, nullable: false),
                Currency = table.Column<string>(type: "varchar(3)", unicode: false, maxLength: 3, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrderSeats", x => new { x.OrderId, x.SeatId });
                table.ForeignKey(
                    name: "FK_OrderSeats_Holds_HoldId",
                    column: x => x.HoldId,
                    principalTable: "Holds",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_OrderSeats_Orders_OrderId",
                    column: x => x.OrderId,
                    principalTable: "Orders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_OrderSeats_Seats_SeatId",
                    column: x => x.SeatId,
                    principalTable: "Seats",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        // Preserve every existing single-seat order, including unpaid and historical orders.
        migrationBuilder.Sql("""
            INSERT INTO dbo.OrderSeats (OrderId, SeatId, HoldId, Label, Tier, Amount, Currency)
            SELECT o.Id, o.SeatId, o.HoldId, s.Label, s.Tier, o.TotalAmount, o.TotalCurrency
            FROM dbo.Orders o INNER JOIN dbo.Seats s ON s.Id = o.SeatId;
            """);

        migrationBuilder.CreateIndex(
            name: "IX_OrderSeats_HoldId",
            table: "OrderSeats",
            column: "HoldId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_OrderSeats_SeatId",
            table: "OrderSeats",
            column: "SeatId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "OrderSeats");

        migrationBuilder.DropColumn(
            name: "SeatCount",
            table: "Orders");
    }
}
