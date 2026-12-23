using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class HotelOnlyRestore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "HotelOnlyStopped",
                schema: "platform",
                table: "Outlets",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HotelOnlyStopped",
                schema: "platform",
                table: "Outlets");
        }
    }
}
