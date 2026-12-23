using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class HotelServices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "TypeId",
                schema: "hotel",
                table: "Stays",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<bool>(
                name: "Visit",
                schema: "hotel",
                table: "Stays",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "HotelOnline",
                schema: "platform",
                table: "Outlets",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "HotelTerms",
                schema: "platform",
                table: "Outlets",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "HotelServices",
                schema: "hotel",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Description = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    Price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Per = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Capacity = table.Column<int>(type: "integer", nullable: true),
                    Exclusive = table.Column<bool>(type: "boolean", nullable: false),
                    Minutes = table.Column<int>(type: "integer", nullable: false),
                    Times = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    NoticeHours = table.Column<int>(type: "integer", nullable: false),
                    Online = table.Column<bool>(type: "boolean", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    Partner = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    LicenceNo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HotelServices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HotelServices_Outlets_OutletId",
                        column: x => x.OutletId,
                        principalSchema: "platform",
                        principalTable: "Outlets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "HotelBookings",
                schema: "hotel",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ServiceId = table.Column<int>(type: "integer", nullable: true),
                    TypeId = table.Column<int>(type: "integer", nullable: true),
                    Arrive = table.Column<DateOnly>(type: "date", nullable: true),
                    Depart = table.Column<DateOnly>(type: "date", nullable: true),
                    StartAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Email = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    People = table.Column<int>(type: "integer", nullable: false),
                    Children = table.Column<int>(type: "integer", nullable: false),
                    Hours = table.Column<int>(type: "integer", nullable: true),
                    UnitPrice = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Web = table.Column<bool>(type: "boolean", nullable: false),
                    StayId = table.Column<int>(type: "integer", nullable: true),
                    EntryId = table.Column<long>(type: "bigint", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HotelBookings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HotelBookings_HotelServices_ServiceId",
                        column: x => x.ServiceId,
                        principalSchema: "hotel",
                        principalTable: "HotelServices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HotelBookings_RoomTypes_TypeId",
                        column: x => x.TypeId,
                        principalSchema: "hotel",
                        principalTable: "RoomTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HotelBookings_StayEntries_EntryId",
                        column: x => x.EntryId,
                        principalSchema: "hotel",
                        principalTable: "StayEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HotelBookings_Stays_StayId",
                        column: x => x.StayId,
                        principalSchema: "hotel",
                        principalTable: "Stays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HotelBookings_Code",
                schema: "hotel",
                table: "HotelBookings",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HotelBookings_EntryId",
                schema: "hotel",
                table: "HotelBookings",
                column: "EntryId");

            migrationBuilder.CreateIndex(
                name: "IX_HotelBookings_OutletId_Status_StartAt",
                schema: "hotel",
                table: "HotelBookings",
                columns: new[] { "OutletId", "Status", "StartAt" });

            migrationBuilder.CreateIndex(
                name: "IX_HotelBookings_ServiceId",
                schema: "hotel",
                table: "HotelBookings",
                column: "ServiceId");

            migrationBuilder.CreateIndex(
                name: "IX_HotelBookings_StayId",
                schema: "hotel",
                table: "HotelBookings",
                column: "StayId");

            migrationBuilder.CreateIndex(
                name: "IX_HotelBookings_TypeId",
                schema: "hotel",
                table: "HotelBookings",
                column: "TypeId");

            migrationBuilder.CreateIndex(
                name: "IX_HotelServices_OutletId_Name",
                schema: "hotel",
                table: "HotelServices",
                columns: new[] { "OutletId", "Name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HotelBookings",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "HotelServices",
                schema: "hotel");

            migrationBuilder.DropColumn(
                name: "Visit",
                schema: "hotel",
                table: "Stays");

            migrationBuilder.DropColumn(
                name: "HotelOnline",
                schema: "platform",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "HotelTerms",
                schema: "platform",
                table: "Outlets");

            migrationBuilder.AlterColumn<int>(
                name: "TypeId",
                schema: "hotel",
                table: "Stays",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);
        }
    }
}
