using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Procurement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ExpectedAt",
                schema: "menu",
                table: "PurchaseOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InvoiceNumber",
                schema: "menu",
                table: "PurchaseOrders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "InvoiceQuantity",
                schema: "menu",
                table: "PurchaseOrders",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "InvoiceUnitPrice",
                schema: "menu",
                table: "PurchaseOrders",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "InvoicedAt",
                schema: "menu",
                table: "PurchaseOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceiveNote",
                schema: "menu",
                table: "PurchaseOrders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ReceivedQuantity",
                schema: "menu",
                table: "PurchaseOrders",
                type: "numeric",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PriceChanges",
                schema: "menu",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SupplierId = table.Column<int>(type: "integer", nullable: false),
                    IngredientId = table.Column<int>(type: "integer", nullable: false),
                    OldPrice = table.Column<decimal>(type: "numeric", nullable: false),
                    NewPrice = table.Column<decimal>(type: "numeric", nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PriceChanges", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PriceChanges",
                schema: "menu");

            migrationBuilder.DropColumn(
                name: "ExpectedAt",
                schema: "menu",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "InvoiceNumber",
                schema: "menu",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "InvoiceQuantity",
                schema: "menu",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "InvoiceUnitPrice",
                schema: "menu",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "InvoicedAt",
                schema: "menu",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "ReceiveNote",
                schema: "menu",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "ReceivedQuantity",
                schema: "menu",
                table: "PurchaseOrders");
        }
    }
}
