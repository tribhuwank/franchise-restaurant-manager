using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CreditNoteDates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreditNoteAt",
                schema: "selling",
                table: "Refunds",
                type: "timestamp with time zone",
                nullable: true);

            // The date is locked with the rest of the credit note.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION selling.credit_notes_locked() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Credit notes cannot be deleted'; END IF;
                    IF (OLD."OutletId", OLD."OrderId", OLD."Amount", OLD."Reason", OLD."CreditNoteNumber", OLD."CreditNoteFor", OLD."CreditNoteTotal", OLD."CreditNoteTax", OLD."CreditNoteAt", OLD."CreatedAt")
                        IS DISTINCT FROM (NEW."OutletId", NEW."OrderId", NEW."Amount", NEW."Reason", NEW."CreditNoteNumber", NEW."CreditNoteFor", NEW."CreditNoteTotal", NEW."CreditNoteTax", NEW."CreditNoteAt", NEW."CreatedAt")
                    THEN RAISE EXCEPTION 'Credit notes cannot be changed'; END IF;
                    RETURN NEW;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION selling.credit_notes_locked() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Credit notes cannot be deleted'; END IF;
                    IF (OLD."OutletId", OLD."OrderId", OLD."Amount", OLD."Reason", OLD."CreditNoteNumber", OLD."CreditNoteFor", OLD."CreditNoteTotal", OLD."CreditNoteTax", OLD."CreatedAt")
                        IS DISTINCT FROM (NEW."OutletId", NEW."OrderId", NEW."Amount", NEW."Reason", NEW."CreditNoteNumber", NEW."CreditNoteFor", NEW."CreditNoteTotal", NEW."CreditNoteTax", NEW."CreatedAt")
                    THEN RAISE EXCEPTION 'Credit notes cannot be changed'; END IF;
                    RETURN NEW;
                END $$;
                """);

            migrationBuilder.DropColumn(
                name: "CreditNoteAt",
                schema: "selling",
                table: "Refunds");
        }
    }
}
