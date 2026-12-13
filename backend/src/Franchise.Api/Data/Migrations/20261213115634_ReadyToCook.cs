using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReadyToCook : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RtcProducts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Sku = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IngredientId = table.Column<int>(type: "integer", nullable: false),
                    MenuItemId = table.Column<int>(type: "integer", nullable: false),
                    NetQuantity = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IngredientsText = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Allergens = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Veg = table.Column<bool>(type: "boolean", nullable: false),
                    Storage = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CookingSteps = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CookMinutes = table.Column<int>(type: "integer", nullable: true),
                    Serves = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RtcProducts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RtcProducts_IngredientId",
                table: "RtcProducts",
                column: "IngredientId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RtcProducts_MenuItemId",
                table: "RtcProducts",
                column: "MenuItemId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RtcProducts_Sku",
                table: "RtcProducts",
                column: "Sku",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RtcProducts");
        }
    }
}
