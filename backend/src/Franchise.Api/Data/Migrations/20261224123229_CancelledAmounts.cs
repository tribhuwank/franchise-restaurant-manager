using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CancelledAmounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CancelledTax",
                schema: "selling",
                table: "Invoices",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CancelledTotal",
                schema: "selling",
                table: "Invoices",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            // The amounts are written once, when the invoice is cancelled, and locked from then on.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION selling.invoices_locked() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Tax invoices cannot be deleted'; END IF;
                    IF (to_jsonb(NEW) - ARRAY['Status','CancelReason','CancelledAt','CancelledByUserId','CancelledTotal','CancelledTax','PrintCount','LastPrintedAt','LastPrintedBy'])
                        IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['Status','CancelReason','CancelledAt','CancelledByUserId','CancelledTotal','CancelledTax','PrintCount','LastPrintedAt','LastPrintedBy'])
                        OR NEW."PrintCount" < OLD."PrintCount"
                        OR (NEW."Status" <> 'Cancelled' AND (NEW."CancelledTotal" IS NOT NULL OR NEW."CancelledTax" IS NOT NULL))
                        OR (OLD."Status" = 'Cancelled' AND (NEW."Status", NEW."CancelReason", NEW."CancelledAt", NEW."CancelledByUserId", NEW."CancelledTotal", NEW."CancelledTax")
                            IS DISTINCT FROM (OLD."Status", OLD."CancelReason", OLD."CancelledAt", OLD."CancelledByUserId", OLD."CancelledTotal", OLD."CancelledTax"))
                    THEN RAISE EXCEPTION 'Tax invoices cannot be changed'; END IF;
                    RETURN NEW;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION selling.invoices_locked() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Tax invoices cannot be deleted'; END IF;
                    IF (to_jsonb(NEW) - ARRAY['Status','CancelReason','CancelledAt','CancelledByUserId','PrintCount','LastPrintedAt','LastPrintedBy'])
                        IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['Status','CancelReason','CancelledAt','CancelledByUserId','PrintCount','LastPrintedAt','LastPrintedBy'])
                        OR NEW."PrintCount" < OLD."PrintCount"
                        OR (OLD."Status" = 'Cancelled' AND (NEW."Status", NEW."CancelReason", NEW."CancelledAt", NEW."CancelledByUserId")
                            IS DISTINCT FROM (OLD."Status", OLD."CancelReason", OLD."CancelledAt", OLD."CancelledByUserId"))
                    THEN RAISE EXCEPTION 'Tax invoices cannot be changed'; END IF;
                    RETURN NEW;
                END $$;
                """);

            migrationBuilder.DropColumn(
                name: "CancelledTax",
                schema: "selling",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "CancelledTotal",
                schema: "selling",
                table: "Invoices");
        }
    }
}
