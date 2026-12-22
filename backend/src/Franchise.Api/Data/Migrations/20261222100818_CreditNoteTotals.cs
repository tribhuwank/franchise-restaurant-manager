using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CreditNoteTotals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CreditNoteTotal",
                schema: "selling",
                table: "Refunds",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            // The new amount is locked with the rest of the credit note.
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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION selling.credit_notes_locked() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Credit notes cannot be deleted'; END IF;
                    IF (OLD."OutletId", OLD."OrderId", OLD."Amount", OLD."Reason", OLD."CreditNoteNumber", OLD."CreditNoteFor", OLD."CreditNoteTax", OLD."CreatedAt")
                        IS DISTINCT FROM (NEW."OutletId", NEW."OrderId", NEW."Amount", NEW."Reason", NEW."CreditNoteNumber", NEW."CreditNoteFor", NEW."CreditNoteTax", NEW."CreatedAt")
                    THEN RAISE EXCEPTION 'Credit notes cannot be changed'; END IF;
                    RETURN NEW;
                END $$;
                """);

            migrationBuilder.DropColumn(
                name: "CreditNoteTotal",
                schema: "selling",
                table: "Refunds");
        }
    }
}
