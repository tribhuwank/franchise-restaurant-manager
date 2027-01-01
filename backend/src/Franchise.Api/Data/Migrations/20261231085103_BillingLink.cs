using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class BillingLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Invoices_OutletId_FiscalYear_Sequence",
                schema: "selling",
                table: "Invoices");

            migrationBuilder.AddColumn<string>(
                name: "BillingBranch",
                schema: "platform",
                table: "Outlets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BillingKey",
                schema: "platform",
                table: "Outlets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "BillingOn",
                schema: "platform",
                table: "Outlets",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "BillingRef",
                schema: "platform",
                table: "Outlets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BillingId",
                schema: "selling",
                table: "Invoices",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_OutletId_BillingId",
                schema: "selling",
                table: "Invoices",
                columns: new[] { "OutletId", "BillingId" },
                unique: true,
                filter: "\"BillingId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_OutletId_FiscalYear_Sequence",
                schema: "selling",
                table: "Invoices",
                columns: new[] { "OutletId", "FiscalYear", "Sequence" },
                unique: true,
                filter: "\"BillingId\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Invoices_OutletId_BillingId",
                schema: "selling",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_OutletId_FiscalYear_Sequence",
                schema: "selling",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "BillingBranch",
                schema: "platform",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "BillingKey",
                schema: "platform",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "BillingOn",
                schema: "platform",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "BillingRef",
                schema: "platform",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "BillingId",
                schema: "selling",
                table: "Invoices");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_OutletId_FiscalYear_Sequence",
                schema: "selling",
                table: "Invoices",
                columns: new[] { "OutletId", "FiscalYear", "Sequence" },
                unique: true);
        }
    }
}
