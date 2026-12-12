using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Reorder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ReorderAt",
                table: "StockLevels",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AutoReorder",
                table: "Outlets",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrders_OutletId_Status",
                table: "PurchaseOrders",
                columns: new[] { "OutletId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PurchaseOrders_OutletId_Status",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "ReorderAt",
                table: "StockLevels");

            migrationBuilder.DropColumn(
                name: "AutoReorder",
                table: "Outlets");
        }
    }
}
