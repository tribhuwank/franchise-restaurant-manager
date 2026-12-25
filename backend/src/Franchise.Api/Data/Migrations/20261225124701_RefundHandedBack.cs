using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RefundHandedBack : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HandedBackAt",
                schema: "selling",
                table: "Refunds",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "HandedBackByUserId",
                schema: "selling",
                table: "Refunds",
                type: "integer",
                nullable: true);

            // Refunds given at the counter before staff could confirm them are taken as done. Those on orders the customer
            // follows from home stay open, so a manager checks each one once: we never tell a customer money came back on a guess.
            migrationBuilder.Sql("""
                UPDATE selling."Refunds" r SET "HandedBackAt" = r."ProcessedAt"
                FROM selling."Orders" o
                WHERE o."Id" = r."OrderId" AND o."TrackingCode" IS NULL AND r."Status" = 'Processed' AND NOT r."ByProvider"
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HandedBackAt",
                schema: "selling",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "HandedBackByUserId",
                schema: "selling",
                table: "Refunds");
        }
    }
}
