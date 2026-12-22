using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Franchise.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class KhataAndTaxRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RecoveryHashes",
                schema: "platform",
                table: "Users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TwoStepAt",
                schema: "platform",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TwoStepKey",
                schema: "platform",
                table: "Users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "TwoStepLast",
                schema: "platform",
                table: "Users",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CbmsFrom",
                schema: "platform",
                table: "Outlets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CbmsPassword",
                schema: "platform",
                table: "Outlets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CbmsUser",
                schema: "platform",
                table: "Outlets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PayQrFile",
                schema: "platform",
                table: "Outlets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PayQrName",
                schema: "platform",
                table: "Outlets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuedByName",
                schema: "selling",
                table: "Invoices",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastPrintedAt",
                schema: "selling",
                table: "Invoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastPrintedBy",
                schema: "selling",
                table: "Invoices",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                schema: "selling",
                table: "Invoices",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CreditAccounts",
                schema: "finance",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Phone = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    Note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Limit = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Balance = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RemindedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreditAccounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CreditAccounts_Outlets_OutletId",
                        column: x => x.OutletId,
                        principalSchema: "platform",
                        principalTable: "Outlets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TaxSyncs",
                schema: "selling",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    InvoiceId = table.Column<int>(type: "integer", nullable: false),
                    RefundId = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RealTime = table.Column<bool>(type: "boolean", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastError = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxSyncs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TaxSyncs_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalSchema: "selling",
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CreditEntries",
                schema: "finance",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AccountId = table.Column<int>(type: "integer", nullable: false),
                    OutletId = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    OrderId = table.Column<int>(type: "integer", nullable: true),
                    RefundId = table.Column<int>(type: "integer", nullable: true),
                    Method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Reference = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreditEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CreditEntries_CreditAccounts_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "finance",
                        principalTable: "CreditAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CreditAccounts_OutletId_Phone",
                schema: "finance",
                table: "CreditAccounts",
                columns: new[] { "OutletId", "Phone" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CreditEntries_AccountId_Id",
                schema: "finance",
                table: "CreditEntries",
                columns: new[] { "AccountId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_CreditEntries_OrderId",
                schema: "finance",
                table: "CreditEntries",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_CreditEntries_OutletId_At",
                schema: "finance",
                table: "CreditEntries",
                columns: new[] { "OutletId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_TaxSyncs_InvoiceId_Kind",
                schema: "selling",
                table: "TaxSyncs",
                columns: new[] { "InvoiceId", "Kind" },
                unique: true,
                filter: "\"RefundId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TaxSyncs_NextAt",
                schema: "selling",
                table: "TaxSyncs",
                column: "NextAt",
                filter: "\"SentAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TaxSyncs_RefundId",
                schema: "selling",
                table: "TaxSyncs",
                column: "RefundId",
                unique: true);

            // Names and payment methods used to be looked up when an invoice was shown; from here on they are part of it.
            migrationBuilder.Sql("""
                UPDATE selling."Invoices" i SET "PaymentMethod" = o."PaymentMethod",
                    "IssuedByName" = (SELECT left(u."DisplayName", 80) FROM platform."Users" u WHERE u."Id" = i."IssuedByUserId")
                FROM selling."Orders" o WHERE o."Id" = i."OrderId";
                """);

            // Tax records can't be edited or deleted, not even by someone with the database open: an issued invoice only ever changes
            // from issued to cancelled (with a reason) or gets another print counted; the sale behind it and its credit notes are fixed.
            migrationBuilder.Sql("""
                CREATE FUNCTION selling.invoices_locked() RETURNS trigger LANGUAGE plpgsql AS $$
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
                CREATE TRIGGER invoices_locked BEFORE UPDATE OR DELETE ON selling."Invoices" FOR EACH ROW EXECUTE FUNCTION selling.invoices_locked();

                CREATE FUNCTION selling.invoiced_lines_locked() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM selling."Invoices" WHERE "OrderId" = CASE WHEN TG_OP = 'INSERT' THEN NEW."OrderId" ELSE OLD."OrderId" END)
                    THEN RAISE EXCEPTION 'The items of an invoiced sale cannot be changed'; END IF;
                    RETURN CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
                END $$;
                CREATE TRIGGER invoiced_lines_locked BEFORE INSERT OR UPDATE OR DELETE ON selling."OrderLines" FOR EACH ROW EXECUTE FUNCTION selling.invoiced_lines_locked();

                CREATE FUNCTION selling.invoiced_orders_locked() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM selling."Invoices" WHERE "OrderId" = OLD."Id") THEN RAISE EXCEPTION 'The amounts of an invoiced sale cannot be changed'; END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER invoiced_orders_locked BEFORE UPDATE ON selling."Orders" FOR EACH ROW
                    WHEN ((OLD."Number", OLD."OutletId", OLD."Subtotal", OLD."Tax", OLD."Total", OLD."Discount", OLD."DeliveryFee", OLD."Currency", OLD."CreatedAt")
                        IS DISTINCT FROM (NEW."Number", NEW."OutletId", NEW."Subtotal", NEW."Tax", NEW."Total", NEW."Discount", NEW."DeliveryFee", NEW."Currency", NEW."CreatedAt"))
                    EXECUTE FUNCTION selling.invoiced_orders_locked();

                CREATE FUNCTION selling.credit_notes_locked() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Credit notes cannot be deleted'; END IF;
                    IF (OLD."OutletId", OLD."OrderId", OLD."Amount", OLD."Reason", OLD."CreditNoteNumber", OLD."CreditNoteFor", OLD."CreditNoteTax", OLD."CreatedAt")
                        IS DISTINCT FROM (NEW."OutletId", NEW."OrderId", NEW."Amount", NEW."Reason", NEW."CreditNoteNumber", NEW."CreditNoteFor", NEW."CreditNoteTax", NEW."CreatedAt")
                    THEN RAISE EXCEPTION 'Credit notes cannot be changed'; END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER credit_notes_locked BEFORE UPDATE OR DELETE ON selling."Refunds" FOR EACH ROW WHEN (OLD."CreditNoteNumber" IS NOT NULL)
                    EXECUTE FUNCTION selling.credit_notes_locked();

                CREATE FUNCTION finance.credit_entries_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Khata entries cannot be changed or deleted'; END $$;
                CREATE TRIGGER credit_entries_append_only BEFORE UPDATE OR DELETE ON finance."CreditEntries"
                    FOR EACH ROW EXECUTE FUNCTION finance.credit_entries_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION IF EXISTS finance.credit_entries_append_only() CASCADE;
                DROP FUNCTION IF EXISTS selling.credit_notes_locked() CASCADE;
                DROP FUNCTION IF EXISTS selling.invoiced_orders_locked() CASCADE;
                DROP FUNCTION IF EXISTS selling.invoiced_lines_locked() CASCADE;
                DROP FUNCTION IF EXISTS selling.invoices_locked() CASCADE;
                """);
            migrationBuilder.DropTable(
                name: "CreditEntries",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "TaxSyncs",
                schema: "selling");

            migrationBuilder.DropTable(
                name: "CreditAccounts",
                schema: "finance");

            migrationBuilder.DropColumn(
                name: "RecoveryHashes",
                schema: "platform",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "TwoStepAt",
                schema: "platform",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "TwoStepKey",
                schema: "platform",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "TwoStepLast",
                schema: "platform",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "CbmsFrom",
                schema: "platform",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "CbmsPassword",
                schema: "platform",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "CbmsUser",
                schema: "platform",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "PayQrFile",
                schema: "platform",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "PayQrName",
                schema: "platform",
                table: "Outlets");

            migrationBuilder.DropColumn(
                name: "IssuedByName",
                schema: "selling",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "LastPrintedAt",
                schema: "selling",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "LastPrintedBy",
                schema: "selling",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                schema: "selling",
                table: "Invoices");
        }
    }
}
