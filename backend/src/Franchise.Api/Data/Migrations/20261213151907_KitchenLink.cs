using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class KitchenLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "KitchenAddress",
                table: "Outlets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "KitchenAddressAt",
                table: "Outlets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KitchenKey",
                table: "Outlets",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "KitchenAddress",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "KitchenAddressAt",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "KitchenKey",
                table: "Outlets");
        }
    }
}
