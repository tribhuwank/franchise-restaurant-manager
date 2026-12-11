using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class OfflineOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ClientOrderId",
                table: "Orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReceivedAt",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            // Orders saved before this change were received when they were created.
            migrationBuilder.Sql("UPDATE \"Orders\" SET \"ReceivedAt\" = \"CreatedAt\";");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_OutletId_ClientOrderId",
                table: "Orders",
                columns: new[] { "OutletId", "ClientOrderId" },
                unique: true,
                filter: "\"ClientOrderId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Orders_OutletId_ClientOrderId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ClientOrderId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ReceivedAt",
                table: "Orders");
        }
    }
}
