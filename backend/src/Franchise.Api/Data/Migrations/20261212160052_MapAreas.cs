using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class MapAreas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "FeePerKm",
                table: "DeliveryZones",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<double>(
                name: "MaxKm",
                table: "DeliveryZones",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Shape",
                table: "DeliveryZones",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FeePerKm",
                table: "DeliveryZones");

            migrationBuilder.DropColumn(
                name: "MaxKm",
                table: "DeliveryZones");

            migrationBuilder.DropColumn(
                name: "Shape",
                table: "DeliveryZones");
        }
    }
}
