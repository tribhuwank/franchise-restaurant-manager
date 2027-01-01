using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using NepalBilling.Data;
using NepalBilling.Rules;

namespace NepalBilling.Api;

public record BookRow(DateOnly Date, string? Miti, string Number, string? AgainstNumber, string? Party, string? PartyPan, decimal Total, decimal Taxable, decimal Vat, string? Reason, bool Cancelled, string? TaxOffice,
    decimal Exempt = 0, decimal TaxableImport = 0, decimal Capital = 0);
public record Book(string Name, string Company, string Pan, DateOnly From, DateOnly To, string? FromMiti, string? ToMiti, IReadOnlyList<BookRow> Rows, decimal Total, decimal Taxable, decimal Vat);

/// <summary>
/// The registers VAT is filed from: bills issued, sales returned (credit notes) and bills cancelled (reverse entries), and the "standard view" of every bill
/// (Electronic Billing Procedure 2082, annex 5). A cancelled bill stays in the sales book and is taken off again in the cancelled book.
/// </summary>
public static class Books
{
    static readonly string[] Names = ["sales", "returns", "cancelled", "purchases", "purchase-returns"];

    static async Task<Book> BuildAsync(BillingDb db, string book, DateOnly from, DateOnly to, string? branch, Caller me)
    {
        var (start, end) = (Nepal.Start(from), Nepal.Start(to.AddDays(1)));
        var company = await db.Companies.AsNoTracking().SingleAsync();
        var bills = Mine(db, branch, me);
        List<BookRow> rows;
        if (book.StartsWith("purchase"))
        {
            var purchases = PurchaseBook.Mine(db, branch, me).Where(p => p.Kind == (book == "purchases" ? PurchaseKind.Purchase : PurchaseKind.Return) && p.Date >= from && p.Date <= to);
            var list = await (from p in purchases join a in db.Purchases on p.AgainstId equals a.Id into bs from a in bs.DefaultIfEmpty() orderby p.Date, p.Id select new { p, Against = a == null ? null : a.Number }).AsNoTracking().ToListAsync();
            rows = [.. list.Select(x => new BookRow(x.p.Date, BikramSambat.TryFrom(x.p.Date)?.ToString(), x.p.Number, x.Against, x.p.SupplierName, x.p.SupplierPan, x.p.Total, x.p.Taxable, x.p.Vat, x.p.Reason, false, null, x.p.Exempt, x.p.TaxableImport, x.p.Capital))];
        }
        else if (book == "returns")
        {
            var list = await (from c in db.CreditNotes join b in bills on c.BillId equals b.Id where c.IssuedAt >= start && c.IssuedAt < end orderby c.IssuedAt, c.Id
                select new { c, b, s = db.Sendings.FirstOrDefault(s => s.CreditNoteId == c.Id) }).AsNoTracking().ToListAsync();
            rows = [.. list.Select(x => new BookRow(Nepal.Day(x.c.IssuedAt), Nepal.Miti(x.c.IssuedAt)?.ToString(), x.c.Number, x.b.Number, x.b.BuyerName, x.b.BuyerPan, x.c.Total, x.c.Total - x.c.Vat, x.c.Vat, x.c.Reason, false, Cbms.StateText(x.s)))];
        }
        else
        {
            var cancelled = book == "cancelled";
            var kind = cancelled ? SendKind.Cancel : SendKind.Bill;
            var q = cancelled ? bills.Where(b => b.CancelledAt >= start && b.CancelledAt < end).OrderBy(b => b.CancelledAt) : bills.Where(b => b.IssuedAt >= start && b.IssuedAt < end).OrderBy(b => b.IssuedAt);
            var list = await q.ThenBy(b => b.Id).Select(b => new { b, s = db.Sendings.FirstOrDefault(s => s.BillId == b.Id && s.Kind == kind) }).AsNoTracking().ToListAsync();
            rows = [.. list.Select(x =>
            {
                var at = cancelled ? x.b.CancelledAt!.Value : x.b.IssuedAt;
                var (total, vat) = cancelled ? (x.b.CancelledTotal!.Value, x.b.CancelledVat!.Value) : (x.b.Total, x.b.Vat);
                return new BookRow(Nepal.Day(at), Nepal.Miti(at)?.ToString(), x.b.Number, null, x.b.BuyerName, x.b.BuyerPan, total, total - vat, vat, x.b.CancelReason, x.b.Status == BillStatus.Cancelled, Cbms.StateText(x.s));
            })];
        }
        return new(book, company.LegalName, company.Pan, from, to, BikramSambat.TryFrom(from)?.ToString(), BikramSambat.TryFrom(to)?.ToString(), rows, rows.Sum(r => r.Total), rows.Sum(r => r.Taxable), rows.Sum(r => r.Vat));
    }

    static IQueryable<Bill> Mine(BillingDb db, string? branch, Caller me)
    {
        var q = db.Bills.AsQueryable();
        if (me.BranchId is int only) q = q.Where(b => b.BranchId == only);
        if (!string.IsNullOrWhiteSpace(branch)) { var code = branch.Trim().ToUpperInvariant(); q = q.Where(b => db.Branches.Any(x => x.Id == b.BranchId && x.Code == code)); }
        return q;
    }

    static string N(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    static string At(DateTimeOffset at) => Nepal.Local(at).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    static (string[] Head, List<string?[]> Rows) Table(Book b)
    {
        if (b.Name.StartsWith("purchase"))
        {
            var back = b.Name == "purchase-returns";
            return (["Date", "Miti", back ? "Debit note no." : "Bill or import declaration no.", .. back ? ["Against bill no."] : Array.Empty<string>(), "Supplier's name", "Supplier's PAN", "Total before VAT", "Exempt", "Taxable", "Taxable import",
                "Taxable capital goods", "VAT", "Grand total", .. back ? ["Reason"] : Array.Empty<string>()],
                [.. b.Rows.Select(r => (string?[])[$"{r.Date:yyyy-MM-dd}", r.Miti, r.Number, .. back ? [r.AgainstNumber] : Array.Empty<string?>(), r.Party, r.PartyPan, N(r.Total - r.Vat), N(r.Exempt), N(r.Taxable), N(r.TaxableImport), N(r.Capital), N(r.Vat), N(r.Total),
                    .. back ? [r.Reason] : Array.Empty<string?>()])]);
        }
        var returns = b.Name == "returns";
        string[] head = ["Date", "Miti", returns ? "Credit note no." : "Invoice no.", .. returns ? ["Against invoice no."] : Array.Empty<string>(), "Buyer's name", "Buyer's PAN", "Total", "Exempt", "Export", "Taxable", "VAT",
            b.Name == "sales" ? "Cancelled later" : "Reason", "Sent to tax department"];
        return (head, [.. b.Rows.Select(r => (string?[])[$"{r.Date:yyyy-MM-dd}", r.Miti, r.Number, .. returns ? [r.AgainstNumber] : Array.Empty<string?>(), r.Party, r.PartyPan, N(r.Total), "0.00", "0.00", N(r.Taxable), N(r.Vat),
            b.Name == "sales" ? r.Cancelled ? "Yes" : "" : r.Reason, r.TaxOffice])]);
    }

    /// <summary>Every bill with the column names the tax department asks for.</summary>
    static async Task<(string[] Head, List<string?[]> Rows)> AllBillsAsync(BillingDb db, DateOnly from, DateOnly to, string? branch, Caller me)
    {
        var (start, end) = (Nepal.Start(from), Nepal.Start(to.AddDays(1)));
        var list = await Mine(db, branch, me).Where(b => b.IssuedAt >= start && b.IssuedAt < end).OrderBy(b => b.IssuedAt).ThenBy(b => b.Id)
            .Select(b => new { b, s = db.Sendings.FirstOrDefault(s => s.BillId == b.Id && s.Kind == SendKind.Bill) }).AsNoTracking().ToListAsync();
        string[] head = ["Fiscal_Year", "Bill_no", "Customer_name", "Customer_PAN", "Bill_Date", "Bill_Miti", "Amount", "Discount", "Taxable_Amount", "Tax_Amount", "Total_Amount", "Sync_with_IRD", "Is_Bill_Printed", "Is_Bill_Active",
            "Printed_Time", "Entered_By", "Printed_By", "Is_realtime", "Payment_Method", "VAT_Refund_Amount", "Transaction_Id"];
        return (head, [.. list.Select(x =>
        {
            var (b, taxable, discount) = (x.b, x.b.Total - x.b.Vat, Vat.Round(x.b.Discount / (1 + Vat.Rate)));
            return (string?[])[b.FiscalYear, b.Number, b.BuyerName, b.BuyerPan, $"{Nepal.Day(b.IssuedAt):yyyy-MM-dd}", Nepal.Miti(b.IssuedAt)?.ToString(), N(taxable + discount), N(discount), N(taxable), N(b.Vat), N(b.Total),
                x.s?.SentAt is not null ? "Yes" : "No", b.PrintCount > 0 ? "Yes" : "No", b.Status == BillStatus.Issued ? "Yes" : "No", At(b.LastPrintedAt ?? b.IssuedAt), b.IssuedBy, b.LastPrintedBy ?? b.IssuedBy,
                x.s is { RealTime: true, SentAt: not null } ? "Yes" : "No", b.PaymentMethod, "", b.TransactionId];
        })]);
    }

    /// <summary>One CSV cell. Text a spreadsheet would run as a formula gets a quote mark in front, since names are typed in by hand.</summary>
    public static string Cell(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if (s[0] is '=' or '+' or '-' or '@' or '\t' or '\r') s = "'" + s;
        return s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    public static IResult Csv(string[] head, IEnumerable<string?[]> rows, string name)
    {
        var sb = new StringBuilder().Append(string.Join(',', head)).Append("\r\n");
        foreach (var r in rows) sb.Append(string.Join(',', r.Select(Cell))).Append("\r\n");
        return Results.File([.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(sb.ToString())], "text/csv", name + ".csv"); // the mark makes Excel read Nepali names correctly
    }

    static IResult Xml(string[] head, IEnumerable<string?[]> rows, string name)
    {
        static string Tag(string h) => string.Concat(h.Where(c => char.IsAsciiLetterOrDigit(c) || c is '_' or ' ')).Trim().Replace(' ', '_');
        static string Safe(string? s) => new([.. (s ?? "").Where(System.Xml.XmlConvert.IsXmlChar)]);
        var doc = new XDocument(new XElement("Book", new XAttribute("name", name), rows.Select(r => new XElement("Row", head.Select((h, i) => new XElement(Tag(h), Safe(r[i])))))));
        return Results.File(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + doc), "application/xml", name + ".xml");
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/books").WithTags("Tax books");
        string[] read = [Role.Admin, Role.Accountant, Role.Auditor, Role.Software];

        // VAT is filed by Nepali month, so that's the starting choice.
        static (DateOnly, DateOnly) Range(DateOnly? from, DateOnly? to, TimeProvider clock)
        {
            var today = Nepal.Day(clock.GetUtcNow());
            var (f, t) = (from ?? (BikramSambat.TryFrom(today) is { } bs ? BikramSambat.ToGregorian(bs with { Day = 1 }) : new(today.Year, today.Month, 1)), to ?? today);
            return t < f ? throw new BillProblem("The end date is before the start date.") : t.DayNumber - f.DayNumber > 400 ? throw new BillProblem("Pick up to 13 months.") : (f, t);
        }

        g.MapGet("/{book}", async (string book, DateOnly? from, DateOnly? to, string? branch, BillingDb db, Caller me, TimeProvider clock) =>
        {
            if (!Names.Contains(book)) return Results.NotFound();
            var (f, t) = Range(from, to, clock);
            return Results.Ok(await BuildAsync(db, book, f, t, branch, me));
        }).For(read).Produces<Book>().WithSummary("A tax book: sales, returns, cancelled, purchases or purchase-returns").WithDescription("Starts at the current Nepali month.");

        g.MapGet("/{book}/{format}", async (string book, string format, DateOnly? from, DateOnly? to, string? branch, BillingDb db, Caller me, TimeProvider clock) =>
        {
            if (!Names.Contains(book) && book != "all-bills" || format is not ("csv" or "xml" or "xlsx")) return Results.NotFound();
            var (f, t) = Range(from, to, clock);
            var (head, rows) = book == "all-bills" ? await AllBillsAsync(db, f, t, branch, me) : Table(await BuildAsync(db, book, f, t, branch, me));
            var name = $"{book}-{f:yyyy-MM-dd}-to-{t:yyyy-MM-dd}";
            return format switch { "csv" => Csv(head, rows, name), "xml" => Xml(head, rows, name), _ => Excel.File(head, rows, name) };
        }).For(read).WithSummary("A tax book as xlsx (Excel), csv or xml").WithDescription("\"all-bills\" is every bill with the tax department's own column names.");
    }
}
