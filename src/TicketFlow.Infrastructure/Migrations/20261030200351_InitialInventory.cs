using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TicketFlow.Infrastructure.Migrations;

/// <inheritdoc />
public partial class InitialInventory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Events",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OrganizerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Slug = table.Column<string>(type: "varchar(120)", unicode: false, maxLength: 120, nullable: false),
                Title = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                Venue = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Events", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Seats",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Label = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                Tier = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                PriceAmount = table.Column<decimal>(type: "decimal(12,3)", precision: 12, scale: 3, nullable: false),
                PriceCurrency = table.Column<string>(type: "varchar(3)", unicode: false, maxLength: 3, nullable: false),
                ActiveHoldId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                HoldExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                SoldOrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Seats", x => x.Id);
                table.UniqueConstraint("AK_Seats_Id_EventId", x => new { x.Id, x.EventId });
                table.ForeignKey(
                    name: "FK_Seats_Events_EventId",
                    column: x => x.EventId,
                    principalTable: "Events",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Holds",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SeatId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Holds", x => x.Id);
                table.ForeignKey(
                    name: "FK_Holds_Seats_SeatId_EventId",
                    columns: x => new { x.SeatId, x.EventId },
                    principalTable: "Seats",
                    principalColumns: new[] { "Id", "EventId" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Orders",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                HoldId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SeatId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TotalAmount = table.Column<decimal>(type: "decimal(12,3)", precision: 12, scale: 3, nullable: false),
                TotalCurrency = table.Column<string>(type: "varchar(3)", unicode: false, maxLength: 3, nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                PaidAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                PaymentReference = table.Column<string>(type: "varchar(120)", unicode: false, maxLength: 120, nullable: true),
                RefundReference = table.Column<string>(type: "varchar(120)", unicode: false, maxLength: 120, nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Orders", x => x.Id);
                table.ForeignKey(
                    name: "FK_Orders_Holds_HoldId",
                    column: x => x.HoldId,
                    principalTable: "Holds",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Orders_Seats_SeatId_EventId",
                    columns: x => new { x.SeatId, x.EventId },
                    principalTable: "Seats",
                    principalColumns: new[] { "Id", "EventId" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Events_Slug",
            table: "Events",
            column: "Slug",
            unique: true,
            filter: "[IsDeleted] = 0");

        migrationBuilder.CreateIndex(
            name: "IX_Events_StartsAt_Id",
            table: "Events",
            columns: new[] { "StartsAt", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_Holds_SeatId_EventId",
            table: "Holds",
            columns: new[] { "SeatId", "EventId" });

        migrationBuilder.CreateIndex(
            name: "IX_Holds_Status_ExpiresAt",
            table: "Holds",
            columns: new[] { "Status", "ExpiresAt" });

        migrationBuilder.CreateIndex(
            name: "IX_Orders_CustomerId_CreatedAt_Id",
            table: "Orders",
            columns: new[] { "CustomerId", "CreatedAt", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_Orders_HoldId",
            table: "Orders",
            column: "HoldId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Orders_SeatId",
            table: "Orders",
            column: "SeatId",
            unique: true,
            filter: "[Status] = 1");

        migrationBuilder.CreateIndex(
            name: "IX_Orders_SeatId_EventId",
            table: "Orders",
            columns: new[] { "SeatId", "EventId" });

        migrationBuilder.CreateIndex(
            name: "IX_Seats_EventId_Label",
            table: "Seats",
            columns: new[] { "EventId", "Label" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Orders");

        migrationBuilder.DropTable(
            name: "Holds");

        migrationBuilder.DropTable(
            name: "Seats");

        migrationBuilder.DropTable(
            name: "Events");
    }
}
