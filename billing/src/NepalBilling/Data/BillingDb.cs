using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace NepalBilling.Data;

/// <summary>One company's database.</summary>
public class BillingDb : DbContext
{
    // One save is one step, with no savepoints: the lines_with_bill lock below knows a new bill by the transaction that made it.
    public BillingDb(DbContextOptions<BillingDb> options) : base(options) => Database.AutoSavepointsEnabled = false;

    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<ApiKey> Keys => Set<ApiKey>();
    public DbSet<Bill> Bills => Set<Bill>();
    public DbSet<BillLine> BillLines => Set<BillLine>();
    public DbSet<CreditNote> CreditNotes => Set<CreditNote>();
    public DbSet<Purchase> Purchases => Set<Purchase>();
    public DbSet<Series> Series => Set<Series>();
    public DbSet<Sending> Sendings => Set<Sending>();
    public DbSet<LogEntry> Log => Set<LogEntry>();

    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        c.Properties<decimal>().HavePrecision(14, 2);
        c.Properties<string>().HaveMaxLength(200);
        c.Properties<Enum>().HaveConversion<string>().HaveMaxLength(24);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Company>(e => { e.Property(x => x.Id).ValueGeneratedNever(); e.ToTable(t => t.HasCheckConstraint("CK_Company_one", "\"Id\" = 1")); e.Property(x => x.CbmsPassword).HasMaxLength(1000); });
        b.Entity<Branch>().HasIndex(x => x.Code).IsUnique();
        b.Entity<User>(e => { e.HasIndex(x => x.Username).IsUnique(); e.Property(x => x.PasswordHash).HasMaxLength(500); });
        b.Entity<Session>(e => { e.HasKey(x => x.Hash); e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade); });
        b.Entity<ApiKey>(e => { e.HasIndex(x => x.Hash).IsUnique(); e.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<Bill>(e =>
        {
            e.HasIndex(x => new { x.BranchId, x.FiscalYear, x.Sequence }).IsUnique();
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => x.SaleRef).IsUnique().HasFilter("\"Status\" = 'Issued'");
            e.HasIndex(x => x.SaleRef).HasDatabaseName("IX_Bills_SaleRef_all");
            e.HasIndex(x => x.IssuedAt);
            e.HasIndex(x => x.CancelledAt);
            e.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.BillId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.CreditNotes).WithOne().HasForeignKey(x => x.BillId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<BillLine>().Property(x => x.Quantity).HasPrecision(12, 3);
        b.Entity<CreditNote>(e =>
        {
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => x.RefundRef).IsUnique();
            e.HasIndex(x => x.IssuedAt);
        });
        b.Entity<Purchase>(e =>
        {
            e.HasIndex(x => x.Date);
            e.HasIndex(x => new { x.SupplierPan, x.Number });
            e.HasIndex(x => x.AgainstId);
            e.HasOne<Purchase>().WithMany().HasForeignKey(x => x.AgainstId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Series>().HasKey(x => new { x.BranchId, x.Kind, x.FiscalYear });
        b.Entity<Sending>(e =>
        {
            e.HasIndex(x => new { x.BillId, x.Kind }).IsUnique().HasFilter("\"CreditNoteId\" IS NULL");
            e.HasIndex(x => x.CreditNoteId).IsUnique();
            e.HasIndex(x => x.NextAt).HasFilter("\"SentAt\" IS NULL");
            e.Property(x => x.LastError).HasMaxLength(300);
            e.HasOne<Bill>().WithMany().HasForeignKey(x => x.BillId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CreditNote>().WithMany().HasForeignKey(x => x.CreditNoteId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<LogEntry>(e => { e.HasIndex(x => x.At); e.Property(x => x.What).HasMaxLength(500); });
    }

    /// <summary>
    /// Run once by the first migration. Issued bills can't be edited or deleted, not even by someone with the database open: a bill only ever goes
    /// from issued to cancelled, or has another print counted. Its lines, its credit notes and the log never change at all.
    /// </summary>
    public const string Locks = """
        CREATE FUNCTION bills_locked() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE may text[] := ARRAY['PrintCount','LastPrintedAt','LastPrintedBy'];
        BEGIN
            IF TG_OP <> 'UPDATE' THEN RAISE EXCEPTION 'Tax invoices cannot be deleted'; END IF;
            IF OLD."Status" = 'Issued' AND NEW."Status" = 'Cancelled' AND coalesce(NEW."CancelReason", '') <> '' THEN
                may := may || ARRAY['Status','CancelReason','CancelledAt','CancelledBy','CancelledTotal','CancelledVat'];
            END IF;
            IF (to_jsonb(NEW) - may) IS DISTINCT FROM (to_jsonb(OLD) - may) OR NEW."PrintCount" < OLD."PrintCount"
            THEN RAISE EXCEPTION 'Tax invoices cannot be changed'; END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER bills_locked BEFORE UPDATE OR DELETE ON "Bills" FOR EACH ROW EXECUTE FUNCTION bills_locked();
        CREATE TRIGGER bills_kept BEFORE TRUNCATE ON "Bills" FOR EACH STATEMENT EXECUTE FUNCTION bills_locked();

        CREATE FUNCTION tax_record_locked() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN RAISE EXCEPTION 'Tax records cannot be changed or deleted'; END $$;
        CREATE TRIGGER lines_locked BEFORE UPDATE OR DELETE OR TRUNCATE ON "BillLines" FOR EACH STATEMENT EXECUTE FUNCTION tax_record_locked();
        CREATE TRIGGER credit_notes_locked BEFORE UPDATE OR DELETE OR TRUNCATE ON "CreditNotes" FOR EACH STATEMENT EXECUTE FUNCTION tax_record_locked();
        CREATE TRIGGER purchases_locked BEFORE UPDATE OR DELETE OR TRUNCATE ON "Purchases" FOR EACH STATEMENT EXECUTE FUNCTION tax_record_locked();
        CREATE TRIGGER log_locked BEFORE UPDATE OR DELETE OR TRUNCATE ON "Log" FOR EACH STATEMENT EXECUTE FUNCTION tax_record_locked();

        -- A line can only be added together with its bill, never to a bill made earlier.
        CREATE FUNCTION lines_with_bill() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM "Bills" b WHERE b."Id" = NEW."BillId" AND b.xmin::text = (pg_current_xact_id()::xid)::text)
            THEN RAISE EXCEPTION 'Lines cannot be added to an issued tax invoice'; END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER lines_with_bill BEFORE INSERT ON "BillLines" FOR EACH ROW EXECUTE FUNCTION lines_with_bill();
        """;
}

/// <summary>For "dotnet ef migrations add" only.</summary>
public class DesignTimeDb : IDesignTimeDbContextFactory<BillingDb>
{
    public BillingDb CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<BillingDb>().UseNpgsql("Host=unused").Options);
}
