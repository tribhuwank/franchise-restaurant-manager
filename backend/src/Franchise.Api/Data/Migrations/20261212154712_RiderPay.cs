using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RiderPay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "RiderBasePay",
                table: "Outlets",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RiderPerKm",
                table: "Outlets",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Tip",
                table: "Orders",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<double>(
                name: "Km",
                table: "DeliveryJobs",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PayoutId",
                table: "DeliveryJobs",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RiderPay",
                table: "DeliveryJobs",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "Tip",
                table: "DeliveryJobs",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "RiderPayouts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    RiderId = table.Column<int>(type: "integer", nullable: false),
                    RiderName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Deliveries = table.Column<int>(type: "integer", nullable: false),
                    Km = table.Column<double>(type: "double precision", nullable: false),
                    Pay = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Tips = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PaidAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PaidById = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RiderPayouts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryJobs_OutletId_RiderId_PayoutId",
                table: "DeliveryJobs",
                columns: new[] { "OutletId", "RiderId", "PayoutId" });

            migrationBuilder.CreateIndex(
                name: "IX_RiderPayouts_OutletId_RiderId_PaidAt",
                table: "RiderPayouts",
                columns: new[] { "OutletId", "RiderId", "PaidAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RiderPayouts");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryJobs_OutletId_RiderId_PayoutId",
                table: "DeliveryJobs");

            migrationBuilder.DropColumn(
                name: "RiderBasePay",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "RiderPerKm",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "Tip",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Km",
                table: "DeliveryJobs");

            migrationBuilder.DropColumn(
                name: "PayoutId",
                table: "DeliveryJobs");

            migrationBuilder.DropColumn(
                name: "RiderPay",
                table: "DeliveryJobs");

            migrationBuilder.DropColumn(
                name: "Tip",
                table: "DeliveryJobs");
        }
    }
}
