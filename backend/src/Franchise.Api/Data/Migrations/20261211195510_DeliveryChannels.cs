using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class DeliveryChannels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Channel",
                table: "Orders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChannelOrderId",
                table: "Orders",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Commission",
                table: "Orders",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "TaxPaidByPlatform",
                table: "Orders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "Channels",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CountryCode = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    CommissionRate = table.Column<decimal>(type: "numeric(6,4)", precision: 6, scale: 4, nullable: false),
                    CommissionTaxRate = table.Column<decimal>(type: "numeric(6,4)", precision: 6, scale: 4, nullable: false),
                    CollectsTax = table.Column<bool>(type: "boolean", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Channels", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_OutletId_Channel_ChannelOrderId",
                table: "Orders",
                columns: new[] { "OutletId", "Channel", "ChannelOrderId" },
                unique: true,
                filter: "\"ChannelOrderId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Channels_Code",
                table: "Channels",
                column: "Code",
                unique: true);

            // Commission rates are starting guesses; head office sets each app's real contract terms.
            migrationBuilder.Sql("""
                INSERT INTO "Channels" ("Code", "Name", "CountryCode", "CommissionRate", "CommissionTaxRate", "CollectsTax", "Active") VALUES
                ('Zomato', 'Zomato', 'IN', 0.25, 0.18, true, true),
                ('Swiggy', 'Swiggy', 'IN', 0.25, 0.18, true, true),
                ('Foodmandu', 'Foodmandu', 'NP', 0.20, 0.13, false, true),
                ('PathaoFood', 'Pathao Food', 'NP', 0.20, 0.13, false, true);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Channels");

            migrationBuilder.DropIndex(
                name: "IX_Orders_OutletId_Channel_ChannelOrderId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Channel",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ChannelOrderId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Commission",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "TaxPaidByPlatform",
                table: "Orders");
        }
    }
}
