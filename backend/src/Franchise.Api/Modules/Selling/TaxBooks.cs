using System.Globalization;
using System.Text;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record TaxBookRow(DateOnly Date, string? Miti, string Number, string? AgainstNumber, string? BuyerName, string? BuyerTaxId, decimal Total, decimal Taxable, decimal Tax,
    string? Reason, bool Cancelled, string? Sync);
public record TaxBook(string Book, string Outlet, string? SellerTaxId, string Currency, string TaxName, DateOnly From, DateOnly To, string? FromMiti, string? ToMiti,
    IReadOnlyList<TaxBookRow> Rows, decimal Total, decimal Taxable, decimal Tax,
    /// <summary>Paid sales in these dates that never got a tax invoice, so they aren't in this book.</summary>
    int SalesWithoutInvoice, decimal SalesWithoutInvoiceTotal);

/// <summary>
/// The registers an accountant files VAT or GST from: tax invoices issued, sales returned (credit notes) and invoices cancelled
/// (reverse entries), plus Nepal's "standard view" of every bill (Electronic Billing Procedure 2082, annex 5).
/// A cancelled invoice stays in the sales book and is taken off again in the cancelled book, less what its credit notes took off, so no number ever goes missing.
/// </summary>
public static class TaxBooks
{
    public static readonly string[] Books = ["sales", "returns", "cancelled"];
    static readonly TimeSpan MaxSpan = TimeSpan.FromDays(400);

    static string? SyncText(TaxSync? s) => s is null ? null : s.SentAt is not null ? "Sent" : s.LastError is null ? "Waiting" : "Not sent";

    public static async Task<TaxBook> BuildAsync(AppDb db, Outlet o, string book, DateOnly from, DateOnly to)
    {
        var c = Countries.Get(o.CountryCode);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone);
        var start = Pos.DayBounds(c, from).Start;
        var end = Pos.DayBounds(c, to).End;
        DateOnly Day(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, tz).DateTime);
        string? Miti(DateTimeOffset at) => c.Code == "NP" ? BikramSambat.TryFrom(Day(at))?.ToString() : null;

        List<TaxBookRow> rows;
        if (book == "returns")
        {
            var list = await (from r in db.Refunds join i in db.Invoices on new { r.OutletId, Number = r.CreditNoteFor! } equals new { i.OutletId, i.Number }
                where r.OutletId == o.Id && r.CreditNoteNumber != null && r.Status != RefundStatus.Failed && (r.CreditNoteAt ?? r.CreatedAt) >= start && (r.CreditNoteAt ?? r.CreatedAt) < end
                orderby r.CreditNoteAt ?? r.CreatedAt, r.Id select new { r, i }).ToListAsync();
            var sync = await SyncsAsync(db, list.Select(x => x.i.Id), TaxSyncKind.Return);
            rows = list.Select(x =>
            {
                // Tips aren't on the invoice, so neither is the part of a refund that gives one back.
                var total = x.r.CreditNoteTotal ?? Math.Min(x.r.Amount, x.i.Total);
                var tax = x.r.CreditNoteTax ?? 0;
                var at = x.r.CreditNoteAt ?? x.r.CreatedAt;
                return new TaxBookRow(Day(at), Miti(at), x.r.CreditNoteNumber!, x.i.Number, x.i.BuyerName, x.i.BuyerTaxId, total, total - tax, tax, x.r.Reason, false,
                    SyncText(sync.FirstOrDefault(s => s.RefundId == x.r.Id)));
            }).ToList();
        }
        else
        {
            var cancelled = book == "cancelled";
            var q = db.Invoices.Where(i => i.OutletId == o.Id);
            q = cancelled ? q.Where(i => i.CancelledAt >= start && i.CancelledAt < end) : q.Where(i => i.IssuedAt >= start && i.IssuedAt < end);
            var list = await q.OrderBy(i => i.IssuedAt).ThenBy(i => i.Sequence).ToListAsync();
            var sync = await SyncsAsync(db, list.Select(i => i.Id), cancelled ? TaxSyncKind.Cancel : TaxSyncKind.Bill);
            rows = list.Select(i =>
            {
                var at = cancelled ? i.CancelledAt!.Value : i.IssuedAt;
                // Cancelling takes back only what the credit notes hadn't.
                var (total, tax) = cancelled ? (i.CancelledTotal ?? i.Total, i.CancelledTax ?? i.Tax) : (i.Total, i.Tax);
                return new TaxBookRow(Day(at), Miti(at), i.Number, null, i.BuyerName, i.BuyerTaxId, total, total - tax, tax, i.CancelReason, i.Status == InvoiceStatus.Cancelled,
                    SyncText(sync.FirstOrDefault(s => s.InvoiceId == i.Id)));
            }).ToList();
        }
        // Food charged to a hotel room is invoiced with the room, so the stay's bill stands for it.
        var missing = await db.Orders.IgnoreQueryFilters().Where(x => x.OutletId == o.Id && x.Kind != OrderKind.TabRound && x.Kind != OrderKind.GiftCardSale && (x.StayId == null || x.Kind == OrderKind.StayBill) && x.CreatedAt >= start && x.CreatedAt < end && !x.TaxPaidByPlatform
                && x.Total > 0 && x.Status != OrderStatus.Cancelled && x.Status != OrderStatus.AwaitingPayment && !db.Invoices.Any(i => i.OrderId == x.Id && i.Status == InvoiceStatus.Issued))
            .GroupBy(x => 1).Select(g => new { Count = g.Count(), Sum = g.Sum(x => x.Total) }).FirstOrDefaultAsync();
        return new TaxBook(book, o.LegalName ?? o.Name, o.TaxRegistration, c.Currency, c.TaxName, from, to,
            c.Code == "NP" ? BikramSambat.TryFrom(from)?.ToString() : null, c.Code == "NP" ? BikramSambat.TryFrom(to)?.ToString() : null,
            rows, rows.Sum(r => r.Total), rows.Sum(r => r.Taxable), rows.Sum(r => r.Tax), missing?.Count ?? 0, missing?.Sum ?? 0);
    }

    static async Task<List<TaxSync>> SyncsAsync(AppDb db, IEnumerable<int> invoiceIds, TaxSyncKind kind)
    {
        var ids = invoiceIds.Distinct().ToList();
        return await db.TaxSyncs.Where(s => ids.Contains(s.InvoiceId) && s.Kind == kind).ToListAsync();
    }

    /// <summary>One CSV cell. Text that a spreadsheet would run as a formula gets a quote mark in front, since buyers' names are typed in by hand.</summary>
    public static string Cell(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if (s[0] is '=' or '+' or '-' or '@' or '\t' or '\r') s = "'" + s;
        return s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    static string N(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);

    static IResult Csv(StringBuilder sb, string name) => // a byte order mark, so Excel reads Nepali names correctly
        Results.File([.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(sb.ToString())], "text/csv", name);

    public static string ToCsv(TaxBook b)
    {
        var sb = new StringBuilder();
        var np = b.FromMiti is not null;
        var title = b.Book switch { "returns" => "Sales return book", "cancelled" => "Cancelled invoices (reverse entry)", _ => "Sales book" };
        sb.AppendLine($"{title},{Cell(b.Outlet)},{(np ? "PAN" : "GSTIN")} {b.SellerTaxId},{b.From:yyyy-MM-dd} to {b.To:yyyy-MM-dd}{(np ? $",Miti {b.FromMiti} to {b.ToMiti}" : "")}");
        sb.AppendLine($"Date{(np ? ",Miti" : "")},{(b.Book == "returns" ? "Credit note no.,Against invoice no." : "Invoice no.")},Buyer's name,Buyer's {(np ? "PAN" : "GSTIN")},Total,Exempt,Export,Taxable,{b.TaxName}{(b.Book == "sales" ? ",Cancelled later" : ",Reason")}{(np ? ",Sent to tax department" : "")}");
        foreach (var r in b.Rows)
            sb.AppendLine(string.Join(',', new[] { r.Date.ToString("yyyy-MM-dd") }.Concat(np ? [r.Miti ?? ""] : []).Append(Cell(r.Number)).Concat(b.Book == "returns" ? [Cell(r.AgainstNumber)] : [])
                .Concat([Cell(r.BuyerName), Cell(r.BuyerTaxId), N(r.Total), "0.00", "0.00", N(r.Taxable), N(r.Tax), b.Book == "sales" ? (r.Cancelled ? "Yes" : "") : Cell(r.Reason)])
                .Concat(np ? [r.Sync ?? ""] : [])));
        sb.AppendLine($"Total{(np ? "," : "")},{(b.Book == "returns" ? "," : "")},,,{N(b.Total)},0.00,0.00,{N(b.Taxable)},{N(b.Tax)}");
        return sb.ToString();
    }

    /// <summary>Every bill with the column names the tax department asks for.</summary>
    static async Task<string> StandardViewAsync(AppDb db, Outlet o, DateOnly from, DateOnly to)
    {
        var c = Countries.Get(o.CountryCode);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone);
        var start = Pos.DayBounds(c, from).Start;
        var end = Pos.DayBounds(c, to).End;
        var list = await (from i in db.Invoices join x in db.Orders.IgnoreQueryFilters() on i.OrderId equals x.Id
            where i.OutletId == o.Id && i.IssuedAt >= start && i.IssuedAt < end orderby i.IssuedAt, i.Sequence
            select new { i, x.Discount, Transaction = db.Payments.Where(p => p.OrderId == x.Id && p.Status == PaymentStatus.Paid).Select(p => p.TransactionId).FirstOrDefault() }).ToListAsync();
        var sync = await SyncsAsync(db, list.Select(x => x.i.Id), TaxSyncKind.Bill);
        string At(DateTimeOffset? t) => t is { } v ? TimeZoneInfo.ConvertTime(v, tz).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : "";
        var sb = new StringBuilder("Fiscal_Year,Bill_no,Customer_name,Customer_PAN,Bill_Date,Bill_Miti,Amount,Discount,Taxable_Amount,Tax_Amount,Total_Amount,Sync_with_IRD,Is_Bill_Printed,Is_Bill_Active,Printed_Time,Entered_By,Printed_By,Is_realtime,Payment_Method,VAT_Refund_Amount,Transaction_Id\r\n");
        foreach (var x in list)
        {
            var i = x.i;
            var s = sync.FirstOrDefault(s => s.InvoiceId == i.Id);
            var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(i.IssuedAt, tz).DateTime);
            // On a VAT-inclusive menu the discount is shown before VAT, like the other amounts.
            var discount = c.TaxMode == TaxMode.Inclusive ? Math.Round(x.Discount / (1 + c.TaxRate), 2, MidpointRounding.AwayFromZero) : x.Discount;
            sb.AppendLine(string.Join(',', Cell(i.FiscalYear), Cell(i.Number), Cell(i.BuyerName), Cell(i.BuyerTaxId), day.ToString("yyyy-MM-dd"), BikramSambat.TryFrom(day)?.ToString() ?? "",
                N(i.Taxable + discount), N(discount), N(i.Taxable), N(i.Tax), N(i.Total), s?.SentAt is not null ? "Yes" : "No", i.PrintCount > 0 ? "Yes" : "No",
                i.Status == InvoiceStatus.Issued ? "Yes" : "No", At(i.LastPrintedAt ?? i.IssuedAt), Cell(i.IssuedByName), Cell(i.LastPrintedBy ?? i.IssuedByName),
                s is { RealTime: true, SentAt: not null } ? "Yes" : "No", Cell(i.PaymentMethod), "", Cell(x.Transaction)));
        }
        return sb.ToString();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/tax-books").WithTags("Tax books").ForOutlet(Roles.Manager);

        static (DateOnly From, DateOnly To, string? Error) Range(Outlet o, DateOnly? from, DateOnly? to, DateTimeOffset now)
        {
            var today = Pos.Today(Countries.Get(o.CountryCode), now);
            // Nepal files VAT by Bikram Sambat month, so that's the starting choice there.
            var first = o.CountryCode == "NP" && BikramSambat.TryFrom(today) is { } bs ? BikramSambat.ToGregorian(bs with { Day = 1 }) : new DateOnly(today.Year, today.Month, 1);
            var (f, t) = (from ?? first, to ?? today);
            return (f, t, t < f ? "The end date is before the start date." : t.DayNumber - f.DayNumber > MaxSpan.TotalDays ? "Pick up to 13 months." : null);
        }

        g.MapGet("/{book}", async (int outletId, string book, DateOnly? from, DateOnly? to, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null || !Books.Contains(book)) return Results.NotFound();
            var (f, t, error) = Range(o, from, to, clock.GetUtcNow());
            return error is not null ? Results.BadRequest(error) : Results.Ok(await BuildAsync(db, o, book, f, t));
        });

        g.MapGet("/{book}/csv", async (int outletId, string book, DateOnly? from, DateOnly? to, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null || !Books.Contains(book) && book != "all-bills") return Results.NotFound();
            var (f, t, error) = Range(o, from, to, clock.GetUtcNow());
            if (error is not null) return Results.BadRequest(error);
            var (start, end) = (Pos.DayBounds(Countries.Get(o.CountryCode), f).Start, Pos.DayBounds(Countries.Get(o.CountryCode), t).End);
            // This list says what the department was sent, which only the billing server knows for its bills.
            if (book == "all-bills" && await db.Invoices.AnyAsync(i => i.OutletId == outletId && i.BillingId != null && i.IssuedAt >= start && i.IssuedAt < end))
                return Results.Problem("Bills in these dates were made on the billing server. Download this list there, under Tax books.", statusCode: 409);
            var text = book == "all-bills" ? await StandardViewAsync(db, o, f, t) : ToCsv(await BuildAsync(db, o, book, f, t));
            return Csv(new StringBuilder(text), $"{book}-{f:yyyy-MM-dd}-to-{t:yyyy-MM-dd}.csv");
        });
    }
}
