using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class FrontOfHouse : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CustomerId",
                schema: "selling",
                table: "Tabs",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GuestName",
                schema: "selling",
                table: "Tabs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Note",
                schema: "selling",
                table: "Orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Allergens",
                schema: "menu",
                table: "MenuItems",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Diet",
                schema: "menu",
                table: "MenuItems",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Allergies",
                schema: "selling",
                table: "Customers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GuestNote",
                schema: "selling",
                table: "Customers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Preferences",
                schema: "selling",
                table: "Customers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Vip",
                schema: "selling",
                table: "Customers",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CustomerId",
                schema: "selling",
                table: "Tabs");

            migrationBuilder.DropColumn(
                name: "GuestName",
                schema: "selling",
                table: "Tabs");

            migrationBuilder.DropColumn(
                name: "Note",
                schema: "selling",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Allergens",
                schema: "menu",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "Diet",
                schema: "menu",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "Allergies",
                schema: "selling",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "GuestNote",
                schema: "selling",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "Preferences",
                schema: "selling",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "Vip",
                schema: "selling",
                table: "Customers");
        }
    }
}
