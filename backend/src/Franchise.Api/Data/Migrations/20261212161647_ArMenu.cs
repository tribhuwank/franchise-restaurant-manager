using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ArMenu : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ArEnabled",
                table: "MenuItems",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ArModel",
                table: "MenuItems",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "ArSizeCm",
                table: "MenuItems",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Aroma",
                table: "MenuItems",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Portion",
                table: "MenuItems",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Spice",
                table: "MenuItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Taste",
                table: "MenuItems",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ArEnabled",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "ArModel",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "ArSizeCm",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "Aroma",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "Portion",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "Spice",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "Taste",
                table: "MenuItems");
        }
    }
}
