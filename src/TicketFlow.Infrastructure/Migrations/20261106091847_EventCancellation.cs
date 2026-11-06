using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TicketFlow.Infrastructure.Migrations;

/// <inheritdoc />
public partial class EventCancellation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "EventCancellations",
            columns: table => new
            {
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RequestKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                RequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EventCancellations", x => x.EventId);
                table.ForeignKey(
                    name: "FK_EventCancellations_Events_EventId",
                    column: x => x.EventId,
                    principalTable: "Events",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_EventCancellations_Users_ActorId",
                    column: x => x.ActorId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "EventCancellationItems",
            columns: table => new
            {
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PreparedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                RetryAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Attempts = table.Column<int>(type: "int", nullable: false),
                LastError = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EventCancellationItems", x => new { x.EventId, x.OrderId });
                table.ForeignKey(
                    name: "FK_EventCancellationItems_EventCancellations_EventId",
                    column: x => x.EventId,
                    principalTable: "EventCancellations",
                    principalColumn: "EventId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_EventCancellationItems_Orders_OrderId",
                    column: x => x.OrderId,
                    principalTable: "Orders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_EventCancellationItems_OrderId",
            table: "EventCancellationItems",
            column: "OrderId");

        migrationBuilder.CreateIndex(
            name: "IX_EventCancellationItems_PreparedAt_RetryAt",
            table: "EventCancellationItems",
            columns: new[] { "PreparedAt", "RetryAt" });

        migrationBuilder.CreateIndex(
            name: "IX_EventCancellations_ActorId_RequestKey",
            table: "EventCancellations",
            columns: new[] { "ActorId", "RequestKey" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "EventCancellationItems");

        migrationBuilder.DropTable(
            name: "EventCancellations");
    }
}
