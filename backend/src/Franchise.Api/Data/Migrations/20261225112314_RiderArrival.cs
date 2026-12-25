using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RiderArrival : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AwayMeters",
                schema: "selling",
                table: "DeliveryJobs",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AwayReason",
                schema: "selling",
                table: "DeliveryJobs",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AwayMeters",
                schema: "selling",
                table: "DeliveryJobs");

            migrationBuilder.DropColumn(
                name: "AwayReason",
                schema: "selling",
                table: "DeliveryJobs");
        }
    }
}
