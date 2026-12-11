using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class OutletReceiptDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Address",
                table: "Outlets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LegalName",
                table: "Outlets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceiptFooter",
                table: "Outlets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxRegistration",
                table: "Outlets",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Address",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "LegalName",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "ReceiptFooter",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "TaxRegistration",
                table: "Outlets");
        }
    }
}
