using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProgramKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "KeyHash",
                schema: "platform",
                table: "Users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KeyHint",
                schema: "platform",
                table: "Users",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "KeyUsedAt",
                schema: "platform",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_KeyHash",
                schema: "platform",
                table: "Users",
                column: "KeyHash",
                unique: true,
                filter: "\"KeyHash\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_KeyHash",
                schema: "platform",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "KeyHash",
                schema: "platform",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "KeyHint",
                schema: "platform",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "KeyUsedAt",
                schema: "platform",
                table: "Users");
        }
    }
}
