using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Hotel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "hotel");

            migrationBuilder.AddColumn<bool>(
                name: "Hotel",
                schema: "platform",
                table: "Outlets",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "HotelCheckIn",
                schema: "platform",
                table: "Outlets",
                type: "character varying(5)",
                maxLength: 5,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HotelCheckOut",
                schema: "platform",
                table: "Outlets",
                type: "character varying(5)",
                maxLength: 5,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HotelConsent",
                schema: "platform",
                table: "Outlets",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "RoomName",
                schema: "selling",
                table: "Orders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StayId",
                schema: "selling",
                table: "Orders",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RoomTypes",
                schema: "hotel",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Sleeps = table.Column<int>(type: "integer", nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoomTypes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RoomTypes_Outlets_OutletId",
                        column: x => x.OutletId,
                        principalSchema: "platform",
                        principalTable: "Outlets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Rooms",
                schema: "hotel",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    TypeId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Floor = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    State = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    StateNote = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    StateAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rooms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Rooms_RoomTypes_TypeId",
                        column: x => x.TypeId,
                        principalSchema: "hotel",
                        principalTable: "RoomTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Stays",
                schema: "hotel",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    TypeId = table.Column<int>(type: "integer", nullable: false),
                    RoomId = table.Column<int>(type: "integer", nullable: true),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Arrive = table.Column<DateOnly>(type: "date", nullable: false),
                    Depart = table.Column<DateOnly>(type: "date", nullable: false),
                    Adults = table.Column<int>(type: "integer", nullable: false),
                    Children = table.Column<int>(type: "integer", nullable: false),
                    GuestName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Email = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    SourceRef = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Meals = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    CheckedInAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CheckedOutAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ConsentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    BillOrderId = table.Column<int>(type: "integer", nullable: true),
                    ChargesNet = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    ChargesTax = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stays", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Stays_RoomTypes_TypeId",
                        column: x => x.TypeId,
                        principalSchema: "hotel",
                        principalTable: "RoomTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Stays_Rooms_RoomId",
                        column: x => x.RoomId,
                        principalSchema: "hotel",
                        principalTable: "Rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StayEntries",
                schema: "hotel",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    StayId = table.Column<int>(type: "integer", nullable: false),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    Note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    OrderId = table.Column<int>(type: "integer", nullable: true),
                    RefundId = table.Column<int>(type: "integer", nullable: true),
                    VoidsId = table.Column<long>(type: "bigint", nullable: true),
                    Method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Reference = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StayEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StayEntries_Stays_StayId",
                        column: x => x.StayId,
                        principalSchema: "hotel",
                        principalTable: "Stays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StayGuests",
                schema: "hotel",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    StayId = table.Column<int>(type: "integer", nullable: false),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Nationality = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Gender = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    BirthDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Minor = table.Column<bool>(type: "boolean", nullable: false),
                    IdType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IdNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    VisaNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    VisaExpires = table.Column<DateOnly>(type: "date", nullable: true),
                    Address = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    TemporaryAddress = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ComingFrom = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    GoingTo = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Purpose = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    GuardianName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    GuardianRelation = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    GuardianPhone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    GuardianAgreed = table.Column<bool>(type: "boolean", nullable: false),
                    FnmisAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AddedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AddedByUserId = table.Column<int>(type: "integer", nullable: true),
                    ErasedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StayGuests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StayGuests_Stays_StayId",
                        column: x => x.StayId,
                        principalSchema: "hotel",
                        principalTable: "Stays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StayVisitors",
                schema: "hotel",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    StayId = table.Column<int>(type: "integer", nullable: false),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IdType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IdNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ArrivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LeftAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StayVisitors", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StayVisitors_Stays_StayId",
                        column: x => x.StayId,
                        principalSchema: "hotel",
                        principalTable: "Stays",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_StayId",
                schema: "selling",
                table: "Orders",
                column: "StayId",
                filter: "\"StayId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Rooms_OutletId_Name",
                schema: "hotel",
                table: "Rooms",
                columns: new[] { "OutletId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Rooms_TypeId",
                schema: "hotel",
                table: "Rooms",
                column: "TypeId");

            migrationBuilder.CreateIndex(
                name: "IX_RoomTypes_OutletId_Name",
                schema: "hotel",
                table: "RoomTypes",
                columns: new[] { "OutletId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StayEntries_OutletId_At",
                schema: "hotel",
                table: "StayEntries",
                columns: new[] { "OutletId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_StayEntries_StayId",
                schema: "hotel",
                table: "StayEntries",
                column: "StayId");

            migrationBuilder.CreateIndex(
                name: "IX_StayEntries_VoidsId",
                schema: "hotel",
                table: "StayEntries",
                column: "VoidsId",
                unique: true,
                filter: "\"VoidsId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StayGuests_OutletId",
                schema: "hotel",
                table: "StayGuests",
                column: "OutletId");

            migrationBuilder.CreateIndex(
                name: "IX_StayGuests_StayId",
                schema: "hotel",
                table: "StayGuests",
                column: "StayId");

            migrationBuilder.CreateIndex(
                name: "IX_Stays_OnePartyInRoom",
                schema: "hotel",
                table: "Stays",
                column: "RoomId",
                unique: true,
                filter: "\"Status\" = 'InHouse'");

            migrationBuilder.CreateIndex(
                name: "IX_Stays_OutletId_Depart",
                schema: "hotel",
                table: "Stays",
                columns: new[] { "OutletId", "Depart" });

            migrationBuilder.CreateIndex(
                name: "IX_Stays_OutletId_Status_Arrive",
                schema: "hotel",
                table: "Stays",
                columns: new[] { "OutletId", "Status", "Arrive" });

            migrationBuilder.CreateIndex(
                name: "IX_Stays_TypeId",
                schema: "hotel",
                table: "Stays",
                column: "TypeId");

            migrationBuilder.CreateIndex(
                name: "IX_StayVisitors_OutletId_ArrivedAt",
                schema: "hotel",
                table: "StayVisitors",
                columns: new[] { "OutletId", "ArrivedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_StayVisitors_StayId",
                schema: "hotel",
                table: "StayVisitors",
                column: "StayId");

            // A guest's bill is a record of money: a mistake is taken off with another line.
            migrationBuilder.Sql("""
                CREATE FUNCTION hotel.stay_entries_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Lines on a guest''s bill cannot be changed or deleted'; END $$;
                CREATE TRIGGER stay_entries_append_only BEFORE UPDATE OR DELETE ON hotel."StayEntries"
                    FOR EACH ROW EXECUTE FUNCTION hotel.stay_entries_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS hotel.stay_entries_append_only() CASCADE;");
            migrationBuilder.DropTable(
                name: "StayEntries",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "StayGuests",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "StayVisitors",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "Stays",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "Rooms",
                schema: "hotel");

            migrationBuilder.DropTable(
                name: "RoomTypes",
                schema: "hotel");

            migrationBuilder.DropIndex(
                name: "IX_Orders_StayId",
                schema: "selling",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Hotel",
                schema: "platform",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "HotelCheckIn",
                schema: "platform",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "HotelCheckOut",
                schema: "platform",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "HotelConsent",
                schema: "platform",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "RoomName",
                schema: "selling",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "StayId",
                schema: "selling",
                table: "Orders");
        }
    }
}
