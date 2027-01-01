using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class StaffDatesOrderHours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "JoinedOn",
                schema: "workforce",
                table: "Staff",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "LeftOn",
                schema: "workforce",
                table: "Staff",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OrderHours",
                schema: "platform",
                table: "Outlets",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "JoinedOn",
                schema: "workforce",
                table: "Staff");

            migrationBuilder.DropColumn(
                name: "LeftOn",
                schema: "workforce",
                table: "Staff");

            migrationBuilder.DropColumn(
                name: "OrderHours",
                schema: "platform",
                table: "Outlets");
        }
    }
}
