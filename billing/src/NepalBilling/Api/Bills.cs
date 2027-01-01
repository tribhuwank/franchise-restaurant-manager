using System.ComponentModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NepalBilling.Data;
using NepalBilling.Rules;
using QRCoder;

namespace NepalBilling.Api;

public record LineRequest(string Name, decimal Quantity, [property: Description("Price of one, 13% VAT included")] decimal UnitPrice, [property: Description("The customs (HS) code, for goods that have one")] string? HsCode = null);
public record BuyerRequest(string? Name, string? Address, string? Pan);
public record BillRequest(
    [property: Description("The branch's code, for example KTM")] string Branch,
    [property: Description("Your own number for the sale, at most 64 characters. Sending the same sale twice gives back the same bill.")] string SaleRef,
    IReadOnlyList<LineRequest> Lines,
    [property: Description("Taken off the lines, VAT included")] decimal Discount = 0,
    string? DiscountLabel = null,
    BuyerRequest? Buyer = null,
    [property: Description("Make a full tax invoice even when an abbreviated one would do")] bool Full = false,
    [property: Description("The buyer has no PAN, for example a visitor from abroad. Name and address are then needed.")] bool BuyerHasNoPan = false,
    string? PaymentMethod = null, string? TransactionId = null,
    [property: Description("The numbers of the order or kitchen slips the bill is made from")] string? Slip = null,
    [property: Description("The person at the till")] string? IssuedBy = null,
    [property: Description("The VAT your software worked out, if it adds up line by line. Accepted when it's within a paisa per line of ours, so both sets of books agree.")] decimal? Vat = null);
public record PrintRequest(string? By);
public record CancelRequest(string Reason, string? By = null);
public record CreditRequest([property: Description("Your own number for the refund. Sending it twice gives back the same credit note.")] string RefundRef, decimal Amount, string Reason, string? By = null);

public record BillLineDto(string Name, decimal Quantity, decimal Rate, decimal Amount, string? HsCode = null);
public record CreditNoteDto(int Id, string? Number, decimal Total, decimal Taxable, decimal Vat, DateTimeOffset? IssuedAt, string? Miti, string? Reason, string? RefundRef,
    [property: Description("The credit note for an 80 mm printer, 42 characters wide")] string Text = "");
public record BillDto(int Id, string Branch, string SaleRef, string Number, string FiscalYear, BillKind Kind, BillStatus Status, DateTimeOffset IssuedAt, string? Miti,
    string SellerName, string? SellerAddress, string SellerPan, string? BuyerName, string? BuyerAddress, string? BuyerPan,
    [property: Description("On a full tax invoice before VAT, on an abbreviated one VAT included")] IReadOnlyList<BillLineDto> Lines,
    decimal Discount, string? DiscountLabel, decimal RefundedBefore, decimal Taxable, decimal Vat, decimal Total, string AmountInWords, string? PaymentMethod, string? TransactionId, string? Slip, string? IssuedBy, int PrintCount,
    string? CancelReason, DateTimeOffset? CancelledAt, decimal? CancelledTotal, decimal? CancelledVat, IReadOnlyList<CreditNoteDto> CreditNotes,
    [property: Description("Sent, Waiting, Not sent, or null when sending to the tax department is off")] string? TaxOffice,
    [property: Description("What the QR code on the printed bill says")] string Qr,
    [property: Description("The bill for an 80 mm printer, 42 characters wide")] string Text);

public class BillProblem(string message, int status = 400) : Exception(message) { public int Status => status; }

/// <summary>Makes, prints, cancels and credits tax invoices.</summary>
public static class Bills
{
    const int Width = 42;
    public static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : Plain(s.Trim()) is var t && t.Length > max ? t[..max] : t;
    // One bill, one line each: no line breaks or control codes that could fake another line on the printout.
    static string Plain(string s) => new([.. s.Select(c => char.IsControl(c) ? ' ' : c)]);
    static bool Cents(decimal v) => v == Vat.Round(v);

    static Task LockAsync(BillingDb db, int branch) => db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(1, {branch})");

    static Money Credited(Bill b) => new(b.CreditNotes.Sum(c => c.Total), b.CreditNotes.Sum(c => c.Vat));

    static async Task<(FiscalYear Year, int Next)> NumberAsync(BillingDb db, int branch, string kind, DateTimeOffset now)
    {
        var fy = FiscalYear.Of(Nepal.Day(now)) ?? throw new BillProblem("The Nepali calendar for this year isn't in the program yet. Update it before billing.", 409);
        var s = await db.Series.FindAsync(branch, kind, fy.Label);
        if (s is null) db.Series.Add(s = new Series { BranchId = branch, Kind = kind, FiscalYear = fy.Label });
        return (fy, s.Next++);
    }

    /// <summary>Which kind of bill the law asks for, or why there can't be one.</summary>
    public static BillKind Decide(decimal total, BuyerRequest? buyer, bool full, bool noPan)
    {
        if (buyer?.Pan is not null && !Nepal.IsPan(buyer.Pan)) throw new BillProblem("The buyer's PAN must be 9 digits.");
        if (total >= Vat.AbbreviatedLimit && buyer?.Pan is null && !noPan) throw new BillProblem($"For bills of Rs {Vat.AbbreviatedLimit:#,##0} or more, the buyer's PAN is required.");
        if (buyer?.Pan is null && !full && total < Vat.AbbreviatedLimit) return BillKind.AbbreviatedTaxInvoice;
        return buyer?.Name is null || buyer.Address is null ? throw new BillProblem("A full tax invoice needs the buyer's name and address.") : BillKind.TaxInvoice;
    }

    public static async Task<(Bill Bill, bool New)> IssueAsync(BillingDb db, BillRequest r, Caller me, DateTimeOffset now)
    {
        var saleRef = r.SaleRef?.Trim();
        if (string.IsNullOrEmpty(saleRef) || saleRef.Length > 64) throw new BillProblem("Give the sale's own number in saleRef, at most 64 characters.");
        var code = r.Branch?.Trim().ToUpperInvariant();
        var branch = await db.Branches.SingleOrDefaultAsync(b => b.Code == code) ?? throw new BillProblem($"There's no branch with the code {code}.");
        if (!branch.Active) throw new BillProblem($"Branch {branch.Code} is closed.", 409);
        if (me.BranchId is int only && only != branch.Id) throw new BillProblem("This key is for another branch.", 403);
        if (r.Lines is null or { Count: 0 or > 500 }) throw new BillProblem("A bill needs 1 to 500 lines.");
        var lines = r.Lines.Select(l =>
        {
            var name = Clean(l.Name, 200) ?? throw new BillProblem("Every line needs a name.");
            if (l.Quantity is <= 0 or > 1_000_000 || l.Quantity != Math.Round(l.Quantity, 3)) throw new BillProblem($"{name}: the quantity must be above zero, with at most 3 decimals.");
            if (l.UnitPrice is < 0 or > 100_000_000 || !Cents(l.UnitPrice)) throw new BillProblem($"{name}: the price must be zero or more, with at most 2 decimals.");
            return new BillLine { Name = name, HsCode = Clean(l.HsCode, 20), Quantity = l.Quantity, UnitPrice = l.UnitPrice, Amount = Vat.Round(l.Quantity * l.UnitPrice) };
        }).ToList();
        var gross = lines.Sum(l => l.Amount);
        if (r.Discount < 0 || !Cents(r.Discount) || r.Discount > gross) throw new BillProblem("The discount must be between zero and the sum of the lines.");
        var total = gross - r.Discount;
        if (total <= 0) throw new BillProblem("There's nothing to bill: the total is zero.");
        if (total > 10_000_000_000m) throw new BillProblem("That total is too large.");
        var sale = Vat.Of(total);
        if (r.Vat is decimal theirs)
        {
            if (!Cents(theirs) || theirs < 0 || Math.Abs(theirs - sale.Vat) > 0.01m * Math.Max(lines.Count, 5)) throw new BillProblem($"The VAT on this sale should be {sale.Vat:0.00}, not {theirs:0.00}.");
            sale = new(total, theirs);
        }
        var buyer = new BuyerRequest(Clean(r.Buyer?.Name, 120), Clean(r.Buyer?.Address, 200), Clean(r.Buyer?.Pan, 20));
        var kind = Decide(total, buyer, r.Full, r.BuyerHasNoPan);
        // The person at the till is left out: someone else trying the same sale again asks for the same bill.
        var print = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            branch.Id, L = lines.Select(l => new object?[] { l.Name, l.HsCode, Num(l.Quantity), Num(l.UnitPrice) }), D = Num(r.Discount), DL = Clean(r.DiscountLabel, 120), buyer, kind, V = Num(sale.Vat), P = Clean(r.PaymentMethod, 40), T = Clean(r.TransactionId, 80), S = Clean(r.Slip, 100),
        })));

        var company = await db.Companies.SingleAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await LockAsync(db, branch.Id);
        var earlier = await db.Bills.Where(b => b.SaleRef == saleRef).ToListAsync();
        if (earlier.SingleOrDefault(b => b.Status == BillStatus.Issued) is { } live)
            return live.Request == print ? (live, false) : throw new BillProblem($"This sale already has bill {live.Number} with other details. Cancel that one first.", 409);
        // Credit notes on an earlier, cancelled bill took part of the sale back already, so the new bill is for the rest.
        var amounts = Vat.Remaining(sale, new(earlier.Sum(b => b.Total - b.CancelledTotal!.Value), earlier.Sum(b => b.Vat - b.CancelledVat!.Value)));
        if (amounts.Total == 0) throw new BillProblem("Everything in this sale has been given back, so there's nothing left to bill.", 409);
        var (fy, seq) = await NumberAsync(db, branch.Id, "B", now);
        var bill = new Bill
        {
            BranchId = branch.Id, Kind = kind, Number = $"{branch.Code}/{fy.Code}/{seq:D6}", FiscalYear = fy.Label, Sequence = seq, IssuedAt = now, SaleRef = saleRef, Request = print,
            SellerName = company.LegalName, SellerAddress = branch.Address ?? company.Address, SellerPan = company.Pan, BuyerName = buyer.Name, BuyerAddress = buyer.Address, BuyerPan = buyer.Pan,
            Discount = r.Discount, DiscountLabel = Clean(r.DiscountLabel, 120), SaleTotal = sale.Total, SaleVat = sale.Vat, Total = amounts.Total, Vat = amounts.Vat,
            PaymentMethod = Clean(r.PaymentMethod, 40), TransactionId = Clean(r.TransactionId, 80), Slip = Clean(r.Slip, 100), IssuedBy = Clean(r.IssuedBy, 80) ?? me.Name, Source = me.Name, Lines = lines,
        };
        db.Bills.Add(bill);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException e) when (e.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { throw new BillProblem("This sale is being billed at another branch.", 409); }
        if (company.CbmsFrom is not null) Cbms.Queue(db, SendKind.Bill, bill.Id, null, now);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return (bill, true);
    }

    static string Num(decimal v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Finds a bill this caller may use, and holds its branch's numbers until the transaction ends.</summary>
    static async Task<Bill> HoldAsync(BillingDb db, int id, Caller me)
    {
        var branch = await db.Bills.Where(b => b.Id == id).Select(b => (int?)b.BranchId).SingleOrDefaultAsync();
        if (branch is null || me.BranchId is int only && only != branch) throw new BillProblem("There's no such bill.", 404);
        await LockAsync(db, branch.Value);
        return await db.Bills.Include(b => b.CreditNotes).SingleAsync(b => b.Id == id);
    }

    public static async Task<Bill> CancelAsync(BillingDb db, int id, CancelRequest r, Caller me, DateTimeOffset now)
    {
        var reason = Clean(r.Reason, 200) ?? throw new BillProblem("Give a reason.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var bill = await HoldAsync(db, id, me);
        if (bill.Status == BillStatus.Cancelled) return bill;
        var left = Vat.Remaining(new(bill.Total, bill.Vat), Credited(bill));
        (bill.Status, bill.CancelReason, bill.CancelledAt, bill.CancelledBy, bill.CancelledTotal, bill.CancelledVat) = (BillStatus.Cancelled, reason, now, Clean(r.By, 80) ?? me.Name, left.Total, left.Vat);
        if (left.Total > 0 && await db.Sendings.AnyAsync(s => s.BillId == id && s.Kind == SendKind.Bill)) Cbms.Queue(db, SendKind.Cancel, id, null, now);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return bill;
    }

    /// <returns>Null when none of the refund was on the bill, or the bill has been given back in full already.</returns>
    public static async Task<CreditNote?> CreditAsync(BillingDb db, int id, CreditRequest r, Caller me, DateTimeOffset now)
    {
        var refundRef = r.RefundRef?.Trim();
        if (string.IsNullOrEmpty(refundRef) || refundRef.Length > 64) throw new BillProblem("Give the refund's own number in refundRef, at most 64 characters.");
        var reason = Clean(r.Reason, 200) ?? throw new BillProblem("Give a reason.");
        if (r.Amount <= 0 || !Cents(r.Amount)) throw new BillProblem("Give an amount above zero, with at most 2 decimals.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var bill = await HoldAsync(db, id, me);
        if (await db.CreditNotes.SingleOrDefaultAsync(c => c.RefundRef == refundRef) is { } done)
            return done.BillId == id && done.Refunded == r.Amount ? done : throw new BillProblem($"This refund already has credit note {done.Number} with other details.", 409);
        if (bill.Status == BillStatus.Cancelled) throw new BillProblem("This bill is cancelled.", 409);
        var back = Vat.Credit(new(bill.Total, bill.Vat), Credited(bill), r.Amount);
        if (back.Total == 0) return null;
        var (fy, seq) = await NumberAsync(db, bill.BranchId, "C", now);
        var branch = await db.Branches.SingleAsync(b => b.Id == bill.BranchId);
        var note = new CreditNote { BillId = id, BranchId = bill.BranchId, Number = $"{branch.Code}/C{fy.Code}/{seq:D5}", FiscalYear = fy.Label, Sequence = seq, IssuedAt = now,
            RefundRef = refundRef, Refunded = r.Amount, Total = back.Total, Vat = back.Vat, Reason = reason, IssuedBy = Clean(r.By, 80) ?? me.Name };
        db.CreditNotes.Add(note);
        await db.SaveChangesAsync();
        if (await db.Sendings.AnyAsync(s => s.BillId == id && s.Kind == SendKind.Bill)) Cbms.Queue(db, SendKind.Return, id, note.Id, now);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return note;
    }

    public static async Task<BillDto> ShowAsync(BillingDb db, int id)
    {
        var b = await db.Bills.AsNoTracking().Include(x => x.Lines.OrderBy(l => l.Id)).Include(x => x.CreditNotes.OrderBy(c => c.Id)).SingleAsync(x => x.Id == id);
        var branch = await db.Branches.Where(x => x.Id == b.BranchId).Select(x => x.Code).SingleAsync();
        var sending = await db.Sendings.AsNoTracking().Where(s => s.BillId == id).OrderBy(s => s.Id).ToListAsync();
        return Build(b, branch, Cbms.StateText(sending.FirstOrDefault(s => s.SentAt is null && s.LastError is not null) ?? sending.FirstOrDefault(s => s.SentAt is null) ?? sending.FirstOrDefault()));
    }

    public static CreditNoteDto Build(CreditNote c, Bill b) => new(c.Id, c.Number, c.Total, c.Total - c.Vat, c.Vat, c.IssuedAt, Nepal.Miti(c.IssuedAt)?.ToString(), c.Reason, c.RefundRef, ToText(c, b));

    /// <summary>The page behind the QR code, for bills the tax department has (Procedure 2082, 6.2). Its address isn't published yet, so this is off until Cbms:VerifyUrl is set.</summary>
    public static string? VerifyUrl { get; set; }
    static string? Verify(Bill b) => VerifyUrl?.Replace("{pan}", b.SellerPan).Replace("{bill}", Uri.EscapeDataString(b.Number)).Replace("{year}", Uri.EscapeDataString(b.FiscalYear)) is { Length: > 0 } url ? $"Check: {url}" : null;

    public static BillDto Build(Bill b, string branch, string? taxOffice)
    {
        var abbreviated = b.Kind == BillKind.AbbreviatedTaxInvoice;
        IReadOnlyList<BillLineDto> lines;
        var (discount, before) = (b.Discount, b.SaleTotal - b.Total);
        if (abbreviated) lines = [.. b.Lines.Select(l => new BillLineDto(l.Name, l.Quantity, l.UnitPrice, l.Amount, l.HsCode))];
        else
        {
            // A full invoice shows each line before VAT, then any discount, then VAT on what's left.
            var taxable = b.SaleTotal - b.SaleVat;
            var gross = b.Discount == 0 ? taxable : Vat.Round(b.Lines.Sum(l => l.Amount) / (1 + Vat.Rate));
            var net = Vat.TaxableLines([.. b.Lines.Select(l => l.Amount)], gross);
            lines = [.. b.Lines.Select((l, i) => new BillLineDto(l.Name, l.Quantity, Vat.Round(net[i] / l.Quantity), net[i], l.HsCode))];
            (discount, before) = (gross - taxable, taxable - (b.Total - b.Vat));
        }
        var miti = Nepal.Miti(b.IssuedAt)?.ToString();
        var qr = string.Join("\n", new[] { $"Seller PAN: {b.SellerPan}", $"Bill no: {b.Number}", $"Date: {miti}", b.BuyerPan is null ? null : $"Buyer PAN: {b.BuyerPan}", $"Total: NPR {b.Total:0.00}", $"VAT: NPR {b.Vat:0.00}", taxOffice is null ? null : Verify(b) }.OfType<string>());
        var dto = new BillDto(b.Id, branch, b.SaleRef, b.Number, b.FiscalYear, b.Kind, b.Status, b.IssuedAt, miti, b.SellerName, b.SellerAddress, b.SellerPan, b.BuyerName, b.BuyerAddress, b.BuyerPan,
            lines, discount, b.DiscountLabel, before, b.Total - b.Vat, b.Vat, b.Total, Nepal.InWords(b.Total), b.PaymentMethod, b.TransactionId, b.Slip, b.IssuedBy, b.PrintCount,
            b.CancelReason, b.CancelledAt, b.CancelledTotal, b.CancelledVat, [.. b.CreditNotes.Select(c => Build(c, b))], taxOffice, qr, "");
        return dto with { Text = ToText(dto) };
    }

    /// <summary>A narrow printout: text in the middle, on the left, or a label with its value on the right.</summary>
    sealed class Paper
    {
        readonly StringBuilder sb = new();
        public void Center(string? s) { if (s is not null) foreach (var p in Wrap(s, Width)) sb.AppendLine(p.PadLeft((Width + p.Length) / 2)); }
        public void Line(string? s) { if (s is not null) foreach (var p in Wrap(s, Width)) sb.AppendLine(p); }
        public void Rule() => sb.AppendLine(new string('-', Width));
        public void Pair(string left, string right)
        {
            if (right.Length > Width - 11) { Line($"{left}: {right}"); return; }
            var parts = Wrap(left, Width - right.Length - 1).ToList();
            foreach (var p in parts.SkipLast(1)) sb.AppendLine(p);
            sb.AppendLine(parts[^1].PadRight(Width - right.Length) + right);
        }
        public void Signature() => sb.AppendLine().AppendLine("Authorised signatory");
        public override string ToString() => sb.ToString();
    }

    static string Clock(DateTimeOffset at) => Nepal.Local(at).ToString("dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture);

    static string ToText(CreditNote c, Bill b)
    {
        var p = new Paper();
        p.Center("CREDIT NOTE");
        p.Center(b.SellerName);
        p.Center(b.SellerAddress);
        p.Center($"PAN: {b.SellerPan}");
        p.Rule();
        p.Pair("Credit note no.", c.Number);
        p.Pair("Date", Clock(c.IssuedAt));
        p.Pair("Miti", Nepal.Miti(c.IssuedAt)?.ToString() ?? "");
        p.Pair("Against invoice", b.Number);
        p.Pair("Invoice date", Clock(b.IssuedAt));
        if (b.BuyerName is not null) p.Line($"Buyer: {b.BuyerName}");
        p.Line(b.BuyerAddress);
        if (b.BuyerPan is not null) p.Line($"Buyer PAN: {b.BuyerPan}");
        p.Rule();
        p.Line($"Reason: {c.Reason}");
        p.Pair("Taxable amount", Nepal.Money(c.Total - c.Vat));
        p.Pair("VAT 13%", Nepal.Money(c.Vat));
        p.Pair("Total NPR", Nepal.Money(c.Total));
        p.Line(Nepal.InWords(c.Total));
        p.Pair("Issued by", c.IssuedBy);
        p.Rule();
        p.Signature();
        return p.ToString();
    }

    static string ToText(BillDto d)
    {
        var p = new Paper();
        var abbreviated = d.Kind == BillKind.AbbreviatedTaxInvoice;
        var cancelled = d.Status == BillStatus.Cancelled;
        if (cancelled) p.Center("*** CANCELLED ***");
        p.Center(abbreviated ? "ABBREVIATED TAX INVOICE" : "TAX INVOICE");
        if (d.PrintCount > 1) p.Center($"COPY OF ORIGINAL - {d.PrintCount - 1}");
        p.Center(d.SellerName);
        p.Center(d.SellerAddress);
        p.Center($"PAN: {d.SellerPan}");
        p.Rule();
        p.Pair("Invoice no.", d.Number);
        p.Pair("Date", Clock(d.IssuedAt));
        p.Pair("Miti", d.Miti ?? "");
        p.Pair("Fiscal year", d.FiscalYear);
        if (d.BuyerName is not null || d.BuyerPan is not null)
        {
            p.Rule();
            p.Line($"Buyer: {d.BuyerName}");
            p.Line(d.BuyerAddress);
            if (d.BuyerPan is not null) p.Line($"Buyer PAN: {d.BuyerPan}");
        }
        p.Rule();
        foreach (var l in d.Lines) { p.Line(l.HsCode is null ? l.Name : $"{l.Name} (HS {l.HsCode})"); p.Pair($"  {Num(l.Quantity)} x {Nepal.Money(l.Rate)}", Nepal.Money(l.Amount)); }
        p.Rule();
        if (d.Discount > 0) p.Pair(d.DiscountLabel is null ? "Less discount" : $"Less discount ({d.DiscountLabel})", "-" + Nepal.Money(d.Discount));
        if (d.RefundedBefore > 0) p.Pair("Less refunded before", "-" + Nepal.Money(d.RefundedBefore));
        if (abbreviated)
        {
            p.Pair("Total NPR (incl. VAT)", Nepal.Money(d.Total));
            p.Pair("  Taxable amount", Nepal.Money(d.Taxable));
            p.Pair("  VAT 13%", Nepal.Money(d.Vat));
        }
        else
        {
            p.Pair("Taxable amount", Nepal.Money(d.Taxable));
            p.Pair("VAT 13%", Nepal.Money(d.Vat));
            p.Pair("Total NPR", Nepal.Money(d.Total));
        }
        p.Line(d.AmountInWords);
        if (d.PaymentMethod is not null) p.Pair("Paid by", d.PaymentMethod);
        if (d.TransactionId is not null) p.Pair("Transaction no.", d.TransactionId);
        if (d.Slip is not null) p.Pair("Order slip no.", d.Slip);
        if (d.IssuedBy is not null) p.Pair("Issued by", d.IssuedBy);
        p.Rule();
        if (!abbreviated) p.Signature();
        if (cancelled)
        {
            p.Line($"Cancelled: {d.CancelReason}");
            if (d.CancelledTotal != d.Total) p.Pair("Amount cancelled", Nepal.Money(d.CancelledTotal ?? 0));
        }
        return p.ToString();
    }

    static IEnumerable<string> Wrap(string text, int width)
    {
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var w = word;
            if (line.Length > 0 && line.Length + 1 + w.Length > width) { yield return line; line = ""; }
            while (w.Length > width) { yield return w[..width]; w = w[width..]; }
            line = line.Length == 0 ? w : line + " " + w;
        }
        yield return line;
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/bills").WithTags("Bills");
        string[] make = [Role.Admin, Role.Biller, Role.Software], read = [.. make, Role.Accountant, Role.Auditor];

        g.MapPost("/", async (BillRequest r, BillingDb db, Caller me, HttpContext http, TimeProvider clock, CbmsSender sender) =>
        {
            var (bill, made) = await IssueAsync(db, r, me, clock.GetUtcNow());
            if (made) sender.Wake();
            var dto = await ShowAsync(db, bill.Id);
            return made ? Results.Created($"/api/v1/bills/{bill.Id}", dto) : Results.Ok(dto);
        }).For(make).Produces<BillDto>(201).Produces<BillDto>().ProducesProblem(400).ProducesProblem(409)
            .WithSummary("Make a tax invoice").WithDescription("Sending the same sale again gives back its bill. The same sale with other details is refused with 409 until its bill is cancelled.");

        g.MapGet("/", async (string? saleRef, string? search, DateOnly? from, DateOnly? to, int? before, BillingDb db, Caller me) =>
        {
            var q = db.Bills.AsNoTracking().AsQueryable();
            if (me.BranchId is int only) q = q.Where(b => b.BranchId == only);
            if (saleRef is not null) q = q.Where(b => b.SaleRef == saleRef);
            if (!string.IsNullOrWhiteSpace(search)) { var s = search.Trim(); q = q.Where(b => b.Number.Contains(s) || b.BuyerName!.ToLower().Contains(s.ToLower()) || b.BuyerPan == s || b.SaleRef == s || b.Slip == s); }
            if (from is { } f) { var at = Nepal.Start(f); q = q.Where(b => b.IssuedAt >= at); }
            if (to is { } t) { var at = Nepal.Start(t.AddDays(1)); q = q.Where(b => b.IssuedAt < at); }
            if (before is int last) q = q.Where(b => b.Id < last);
            return await q.OrderByDescending(b => b.Id).Take(100).Select(b => new { b.Id, b.Number, b.SaleRef, b.Status, b.Kind, b.IssuedAt, b.BuyerName, b.BuyerPan, b.Total, b.Vat, Credited = b.CreditNotes.Sum(c => c.Total) }).ToListAsync();
        }).For(read).WithSummary("Find bills, newest first").WithDescription("100 at a time. Pass the last id as \"before\" for the next ones.");

        async Task<bool> MayAsync(BillingDb db, Caller me, int id) => await db.Bills.AnyAsync(b => b.Id == id && (me.BranchId == null || b.BranchId == me.BranchId));

        g.MapGet("/{id:int}", async (int id, BillingDb db, Caller me) => await MayAsync(db, me, id) ? Results.Ok(await ShowAsync(db, id)) : Results.Problem("There's no such bill.", statusCode: 404))
            .For(read).Produces<BillDto>().WithSummary("Show a bill");

        g.MapGet("/{id:int}/qr.svg", async (int id, BillingDb db, Caller me) =>
        {
            if (!await MayAsync(db, me, id)) return Results.NotFound();
            var text = (await ShowAsync(db, id)).Qr;
            using var data = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M, forceUtf8: true);
            return Results.Text(new SvgQRCode(data).GetGraphic(4), "image/svg+xml");
        }).For(read).WithSummary("The bill's QR code as a picture");

        g.MapPost("/{id:int}/print", async (int id, PrintRequest? r, BillingDb db, Caller me, TimeProvider clock) =>
        {
            if (!await MayAsync(db, me, id)) return Results.Problem("There's no such bill.", statusCode: 404);
            var (now, by) = (clock.GetUtcNow(), Clean(r?.By, 80) ?? me.Name);
            await db.Bills.Where(b => b.Id == id).ExecuteUpdateAsync(s => s.SetProperty(b => b.PrintCount, b => b.PrintCount + 1).SetProperty(b => b.LastPrintedAt, now).SetProperty(b => b.LastPrintedBy, by));
            return Results.Ok(await ShowAsync(db, id));
        }).For(make).Produces<BillDto>().WithSummary("Count a reprint").WithDescription("The first print comes with the bill. Call this for every one after it: the text then says COPY OF ORIGINAL.");

        g.MapPost("/{id:int}/cancel", async (int id, CancelRequest r, BillingDb db, Caller me, TimeProvider clock, CbmsSender sender) =>
        {
            await CancelAsync(db, id, r, me, clock.GetUtcNow());
            sender.Wake();
            return Results.Ok(await ShowAsync(db, id));
        }).For(Role.Admin, Role.Software).Produces<BillDto>().ProducesProblem(404).WithSummary("Cancel a bill").WithDescription("The bill stays in the books with a reverse entry. Its number is never used again. The sale can then be billed again.");

        g.MapPost("/{id:int}/credit-notes", async (int id, CreditRequest r, BillingDb db, Caller me, TimeProvider clock, CbmsSender sender) =>
        {
            var note = await CreditAsync(db, id, r, me, clock.GetUtcNow());
            sender.Wake();
            return Results.Ok(note is null ? new CreditNoteDto(0, null, 0, 0, 0, null, null, null, r.RefundRef) : Build(note, await db.Bills.AsNoTracking().SingleAsync(b => b.Id == id)));
        }).For(Role.Admin, Role.Software).Produces<CreditNoteDto>().ProducesProblem(409).WithSummary("Give a credit note for a refund").WithDescription("The number is null when none of the refund was on the bill, such as a tip.");
    }
}
