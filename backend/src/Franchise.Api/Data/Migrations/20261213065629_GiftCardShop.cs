using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class GiftCardShop : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Kind",
                table: "Orders",
                type: "character varying(12)",
                maxLength: 12,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldMaxLength: 10);

            migrationBuilder.CreateTable(
                name: "GiftCardPurchases",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OrderId = table.Column<int>(type: "integer", nullable: false),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    BuyerName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    BuyerPhone = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    RecipientName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    RecipientPhone = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    Message = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    GiftCardId = table.Column<int>(type: "integer", nullable: true),
                    Texted = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GiftCardPurchases", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GiftCardPurchases_OrderId",
                table: "GiftCardPurchases",
                column: "OrderId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GiftCardPurchases");

            migrationBuilder.AlterColumn<string>(
                name: "Kind",
                table: "Orders",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(12)",
                oldMaxLength: 12);
        }
    }
}
