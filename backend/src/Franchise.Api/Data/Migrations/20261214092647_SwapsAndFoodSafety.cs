using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SwapsAndFoodSafety : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "QrToken",
                schema: "workforce",
                table: "Equipment",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ShiftSwaps",
                schema: "workforce",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    RotaShiftId = table.Column<int>(type: "integer", nullable: false),
                    FromStaffId = table.Column<int>(type: "integer", nullable: false),
                    TakenByStaffId = table.Column<int>(type: "integer", nullable: true),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecidedByUserId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftSwaps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShiftSwaps_RotaShifts_RotaShiftId",
                        column: x => x.RotaShiftId,
                        principalSchema: "workforce",
                        principalTable: "RotaShifts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TempSensors",
                schema: "workforce",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    MinC = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    MaxC = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    DeviceKeyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    LastAlarmAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TempSensors", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TempReadings",
                schema: "workforce",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SensorId = table.Column<int>(type: "integer", nullable: false),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Celsius = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    Source = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: true),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    OutOfRange = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TempReadings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TempReadings_TempSensors_SensorId",
                        column: x => x.SensorId,
                        principalSchema: "workforce",
                        principalTable: "TempSensors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_QrToken",
                schema: "workforce",
                table: "Equipment",
                column: "QrToken",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwaps_OutletId_Status",
                schema: "workforce",
                table: "ShiftSwaps",
                columns: new[] { "OutletId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwaps_RotaShiftId",
                schema: "workforce",
                table: "ShiftSwaps",
                column: "RotaShiftId");

            migrationBuilder.CreateIndex(
                name: "IX_TempReadings_OutletId_At",
                schema: "workforce",
                table: "TempReadings",
                columns: new[] { "OutletId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_TempReadings_SensorId_At",
                schema: "workforce",
                table: "TempReadings",
                columns: new[] { "SensorId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_TempSensors_DeviceKeyHash",
                schema: "workforce",
                table: "TempSensors",
                column: "DeviceKeyHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TempSensors_OutletId",
                schema: "workforce",
                table: "TempSensors",
                column: "OutletId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ShiftSwaps",
                schema: "workforce");

            migrationBuilder.DropTable(
                name: "TempReadings",
                schema: "workforce");

            migrationBuilder.DropTable(
                name: "TempSensors",
                schema: "workforce");

            migrationBuilder.DropIndex(
                name: "IX_Equipment_QrToken",
                schema: "workforce",
                table: "Equipment");

            migrationBuilder.DropColumn(
                name: "QrToken",
                schema: "workforce",
                table: "Equipment");
        }
    }
}
