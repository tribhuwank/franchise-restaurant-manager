using System.Globalization;
using System.Security.Claims;
using System.Text;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record IssueInvoice(string? BuyerName, string? BuyerAddress, string? BuyerTaxId, string? BuyerState, bool Full = false);
public record CancelInvoice(string Reason);
public record InvoiceLine(string Name, int Quantity, decimal Rate, decimal Amount);
public record InvoiceTax(string Label, decimal Rate, decimal Amount);
public record InvoiceDto(
    int Id, int OrderId, int OrderNumber, InvoiceKind Kind, InvoiceStatus Status, string Title, string Number, string FiscalYear,
    DateTimeOffset IssuedAt, string LocalDate,
    string SellerName, string? SellerAddress, string SellerTaxIdLabel, string SellerTaxId, string? PlaceOfSupply, string? Sac,
    string? BuyerName, string? BuyerAddress, string? BuyerTaxId, string? BuyerState,
    IReadOnlyList<InvoiceLine> Lines, string Currency,
    /// <summary>Taken off the lines above, on the same basis as them (before VAT on a full Nepal invoice).</summary>
    decimal Discount, string? DiscountLabel,
    decimal Taxable, IReadOnlyList<InvoiceTax> Taxes, decimal Total,
    bool PricesIncludeTax, string AmountInWords, int PrintCount, string? CancelReason,
    /// <summary>Plain text, 42 characters wide, for 80 mm thermal printers.</summary>
    string Text,
    /// <summary>Nepal: the bill's date in the Bikram Sambat calendar, who issued it and how it was paid.</summary>
    string? Miti = null, string? IssuedBy = null, string? PaymentMethod = null,
    /// <summary>Nepal: what the QR code on the bill says (seller, bill number and date, buyer's PAN, total and VAT).</summary>
    string? Qr = null,
    /// <summary>Refunds left out of this invoice, because a cancelled invoice for the same sale already has their credit notes. On the same basis as the lines.</summary>
    decimal RefundedBefore = 0,
    /// <summary>How much of the invoice cancelling it took back.</summary>
    decimal? CancelledTotal = null);

public static class Invoices
{
    const int Width = Receipts.Width;

    public static InvoiceDto Build(Invoice inv, Order order)
    {
        var c = Countries.All.Values.Single(x => x.Currency == inv.Currency);
        var local = TimeZoneInfo.ConvertTime(inv.IssuedAt, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone));
        var abbreviated = inv.Kind == InvoiceKind.AbbreviatedTaxInvoice;

        IReadOnlyList<InvoiceLine> lines;
        var discount = order.Discount;
        // An own-delivery charge is billed as one more line.
        var items = order.Lines.Select(l => (l.Name, l.Quantity, l.UnitPrice)).ToList();
        if (order.DeliveryFee > 0) items.Add((DeliveryCharge.Name, 1, order.DeliveryFee));
        if (c.TaxMode == TaxMode.Inclusive && !abbreviated)
        {
            // A full Nepal invoice shows each line's value before VAT, then any discount, then VAT on what's left.
            var gross = items.Sum(l => l.UnitPrice * l.Quantity);
            var grossTaxable = discount == 0 ? order.Subtotal : Math.Round(gross / (1 + c.TaxRate), 2, MidpointRounding.AwayFromZero);
            var taxable = Invoicing.TaxableLines(items.Select(l => l.UnitPrice * l.Quantity).ToList(), c.TaxRate, grossTaxable);
            lines = items.Select((l, i) => new InvoiceLine(l.Name, l.Quantity,
                Math.Round(taxable[i] / l.Quantity, 2, MidpointRounding.AwayFromZero), taxable[i])).ToList();
            discount = grossTaxable - order.Subtotal;
        }
        else lines = items.Select(l => new InvoiceLine(l.Name, l.Quantity, l.UnitPrice, l.UnitPrice * l.Quantity)).ToList();

        IReadOnlyList<InvoiceTax> taxes;
        if (c.Code == "IN")
        {
            // Restaurant service is supplied where the outlet is, so it is always intra-state: half CGST, half SGST.
            var cgst = Math.Round(inv.Tax / 2, 2, MidpointRounding.AwayFromZero);
            taxes = [new("CGST", c.TaxRate / 2, cgst), new("SGST", c.TaxRate / 2, inv.Tax - cgst)];
        }
        else taxes = [new(c.TaxName, c.TaxRate, inv.Tax)];

        var title = abbreviated ? "Abbreviated Tax Invoice" : "Tax Invoice";
        var dto = new InvoiceDto(inv.Id, order.Id, order.Number, inv.Kind, inv.Status, title, inv.Number, inv.FiscalYear,
            inv.IssuedAt, local.ToString("dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture),
            inv.SellerName, inv.SellerAddress, c.TaxRegistrationLabel, inv.SellerTaxId, inv.PlaceOfSupply, c.Code == "IN" ? Invoicing.RestaurantSac : null,
            inv.BuyerName, inv.BuyerAddress, inv.BuyerTaxId, inv.BuyerState,
            lines, inv.Currency, discount, order.DiscountLabel, inv.Taxable, taxes, inv.Total, c.TaxMode == TaxMode.Inclusive && abbreviated,
            Invoicing.InWords(inv.Total, inv.Currency), inv.PrintCount, inv.CancelReason, "",
            BikramSambat.Miti(c, inv.IssuedAt), inv.IssuedByName, inv.PaymentMethod,
            RefundedBefore: abbreviated ? order.Total - inv.Total : order.Subtotal - inv.Taxable, CancelledTotal: inv.CancelledTotal);
        if (c.Code == "NP")
        {
            var day = DateOnly.FromDateTime(local.DateTime);
            dto = dto with { Qr = string.Join("\n", new[] { $"Seller PAN: {inv.SellerTaxId}", $"Bill no: {inv.Number}", $"Date: {BikramSambat.TryFrom(day)?.ToString() ?? $"{day:yyyy-MM-dd}"}",
                inv.BuyerTaxId is null ? null : $"Buyer PAN: {inv.BuyerTaxId}", $"Total: NPR {inv.Total:0.00}", $"VAT: NPR {inv.Tax:0.00}" }.OfType<string>()) };
        }
        // What the billing server printed is the bill; this app's own layout only stands in on screen when that server can't be reached.
        return inv.BillText is null ? dto with { Text = ToText(dto, c) } : dto with { Text = inv.BillText, Qr = inv.BillQr };
    }

    static string ToText(InvoiceDto d, CountryRules c)
    {
        var sb = new StringBuilder();
        var rule = new string('-', Width);
        void Center(string? s) { if (string.IsNullOrWhiteSpace(s)) return; foreach (var p in Wrap(s, Width)) sb.AppendLine(p.PadLeft((Width + p.Length) / 2)); }
        void Line(string? s) { if (string.IsNullOrWhiteSpace(s)) return; foreach (var p in Wrap(s, Width)) sb.AppendLine(p); }
        void Pair(string left, string right)
        {
            var parts = Wrap(left, Math.Max(Width - right.Length - 1, 10)).ToList();
            for (var i = 0; i < parts.Count - 1; i++) sb.AppendLine(parts[i]);
            sb.AppendLine(parts[^1].PadRight(Width - right.Length) + right);
        }
        string Pct(decimal r) => $"{r * 100:0.##}%";

        if (d.Status == InvoiceStatus.Cancelled) Center("*** CANCELLED ***");
        Center(Brand.Name.ToUpperInvariant());
        Center(d.Title.ToUpperInvariant());
        if (d.PrintCount > 1) Center($"COPY OF ORIGINAL - {d.PrintCount - 1}");
        Center(d.SellerName);
        Center(d.SellerAddress);
        Center($"{d.SellerTaxIdLabel}: {d.SellerTaxId}");
        sb.AppendLine(rule);
        Pair("Invoice no.", d.Number);
        Pair("Date", d.LocalDate);
        if (d.Miti is not null) Pair("Miti", d.Miti);
        Pair("Fiscal year", d.FiscalYear);
        Pair("Order", $"#{d.OrderNumber}");
        if (d.PlaceOfSupply is not null) Pair("Place of supply", d.PlaceOfSupply);
        if (d.BuyerName is not null || d.BuyerTaxId is not null)
        {
            sb.AppendLine(rule);
            Line($"Buyer: {d.BuyerName}");
            Line(d.BuyerAddress);
            if (d.BuyerState is not null) Line($"State: {d.BuyerState}");
            if (d.BuyerTaxId is not null) Line($"Buyer {d.SellerTaxIdLabel}: {d.BuyerTaxId}");
        }
        sb.AppendLine(rule);
        if (d.Sac is not null) Line($"SAC {d.Sac} Restaurant service");
        foreach (var l in d.Lines)
        {
            sb.AppendLine(l.Name.Length <= Width ? l.Name : l.Name[..Width]);
            Pair($"  {l.Quantity} x {Invoicing.Money(l.Rate)}", Invoicing.Money(l.Amount));
        }
        sb.AppendLine(rule);
        if (d.Discount > 0) Pair($"Less discount ({d.DiscountLabel})", "-" + Invoicing.Money(d.Discount));
        if (d.RefundedBefore > 0) Pair("Less refunded before", "-" + Invoicing.Money(d.RefundedBefore));
        if (d.PricesIncludeTax)
        {
            Pair($"Total {d.Currency} (incl. {c.TaxName})", Invoicing.Money(d.Total));
            Pair("  Taxable amount", Invoicing.Money(d.Taxable));
            foreach (var t in d.Taxes) Pair($"  {t.Label} {Pct(t.Rate)}", Invoicing.Money(t.Amount));
        }
        else
        {
            Pair("Taxable amount", Invoicing.Money(d.Taxable));
            foreach (var t in d.Taxes) Pair($"{t.Label} {Pct(t.Rate)}", Invoicing.Money(t.Amount));
            Pair($"Total {d.Currency}", Invoicing.Money(d.Total));
        }
        Line(d.AmountInWords);
        if (d.PaymentMethod is not null) Pair("Paid by", d.PaymentMethod == CreditAccounts.Method ? "Credit (khata)" : d.PaymentMethod);
        if (d.IssuedBy is not null) Pair("Issued by", d.IssuedBy);
        sb.AppendLine(rule);
        if (d.Kind == InvoiceKind.TaxInvoice)
        {
            sb.AppendLine();
            sb.AppendLine("Authorised signatory");
        }
        if (d.Status == InvoiceStatus.Cancelled)
        {
            Line($"Cancelled: {d.CancelReason}");
            if (d.CancelledTotal is decimal back && back != d.Total) Pair("Amount cancelled", Invoicing.Money(back));
        }
        return sb.ToString();
    }

    static IEnumerable<string> Wrap(string text, int width)
    {
        var line = new StringBuilder();
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var w = word;
            while (w.Length > width) { if (line.Length > 0) { yield return line.ToString(); line.Clear(); } yield return w[..width]; w = w[width..]; }
            if (line.Length > 0 && line.Length + 1 + w.Length > width) { yield return line.ToString(); line.Clear(); }
            if (line.Length > 0) line.Append(' ');
            line.Append(w);
        }
        if (line.Length > 0) yield return line.ToString();
    }

    static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];

    /// <summary>Checks the buyer details against the country's rules and decides which kind of invoice to issue.</summary>
    public static (InvoiceKind Kind, string? Error) Decide(CountryRules c, decimal total, string? name, string? address, string? taxId, string? state, bool full, bool stay = false)
    {
        if (taxId is not null && !Invoicing.IsValidTaxId(c, taxId))
            return (default, c.Code == "IN" ? "GSTIN must be 15 characters, like 29ABCDE1234F1Z5." : "PAN must be 9 digits.");

        if (c.Code == "IN")
        {
            if (taxId is not null && (name is null || address is null))
                return (default, "A registered buyer needs a name and address on the invoice.");
            if (taxId is null && total >= Invoicing.IndiaUnregisteredDetailsLimit && (name is null || address is null || state is null))
                return (default, $"For bills of ₹{Invoicing.IndiaUnregisteredDetailsLimit:#,##0} or more, give the buyer's name, address and state.");
            return (InvoiceKind.TaxInvoice, null);
        }

        // A hotel guest from abroad has no PAN: their name and address go on a full invoice instead. See docs/HOTEL.md.
        if (total >= Invoicing.NepalAbbreviatedLimit && taxId is null && !stay)
            return (default, $"For bills of NPR {Invoicing.NepalAbbreviatedLimit:#,##0} or more, the buyer's PAN is required.");
        if (taxId is null && !full && total < Invoicing.NepalAbbreviatedLimit)
            return (InvoiceKind.AbbreviatedTaxInvoice, null);
        if (name is null || address is null)
            return (default, stay ? "A tax invoice of NPR 10,000 or more needs the guest's name and address." : "A full tax invoice needs the buyer's name and address.");
        return (InvoiceKind.TaxInvoice, null);
    }

    static async Task<Invoice?> Live(AppDb db, int outletId, int orderId) =>
        await db.Invoices.SingleOrDefaultAsync(i => i.OutletId == outletId && i.OrderId == orderId && i.Status == InvoiceStatus.Issued);

    /// <summary>The front desk prints invoices for guests' bills, not for restaurant sales.</summary>
    static async ValueTask<object?> OnlyGuestBills(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        if (http.User.Role() != Roles.FrontDesk) return await next(ctx);
        var (outlet, order) = (Convert.ToInt32(http.GetRouteValue("outletId")), Convert.ToInt32(http.GetRouteValue("orderId")));
        var db = http.RequestServices.GetRequiredService<AppDb>();
        return await db.Orders.IgnoreQueryFilters().AnyAsync(o => o.Id == order && o.OutletId == outlet && o.Kind == OrderKind.StayBill) ? await next(ctx) : Results.Forbid();
    }

    static Task<Order?> LoadOrder(AppDb db, int outletId, int orderId) =>
        db.Orders.IgnoreQueryFilters().Include(o => o.Lines.OrderBy(l => l.Id)).SingleOrDefaultAsync(o => o.Id == orderId && o.OutletId == outletId && o.Kind != OrderKind.GiftCardSale);

    /// <param name="Field">Something the cashier can correct in the buyer's details.</param>
    public record Refusal(string Message, bool Field = false);

    static Invoice Show(Invoice inv, BillingLink.Bill bill)
    {
        (inv.BillText, inv.BillQr) = (bill.Text, bill.Qr);
        return inv;
    }

    /// <summary>
    /// Checks the buyer and issues the invoice with the next number, or has the billing server in Nepal issue it when the outlet uses that
    /// (<see cref="BillingLinkException"/> when it can't). Call inside a transaction, and save nothing if it's refused.
    /// </summary>
    public static async Task<(Invoice? Invoice, Refusal? Error)> CreateAsync(AppDb db, Outlet outlet, Order order, IssueInvoice req, ClaimsPrincipal user, DateTimeOffset now, BillingLink link)
    {
        var c = Countries.Get(outlet.CountryCode);
        if (string.IsNullOrWhiteSpace(outlet.TaxRegistration))
            return (null, new($"Head office must set this outlet's {c.TaxRegistrationLabel} before tax invoices can be issued."));
        if (c.Code == "IN" && string.IsNullOrWhiteSpace(outlet.Region))
            return (null, new("Head office must set this outlet's state (place of supply) first."));

        var name = Clean(req.BuyerName, 120);
        var address = Clean(req.BuyerAddress, 200);
        var taxId = Clean(req.BuyerTaxId, 15)?.ToUpperInvariant();
        var state = Clean(req.BuyerState, 40);
        var (kind, error) = Decide(c, order.Total, name, address, taxId, state, req.Full, order.Kind == OrderKind.StayBill);
        if (error is not null) return (null, new(error, true));

        var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone)).DateTime);
        FiscalYear fy;
        try { fy = Invoicing.FiscalYearOf(c, localDate); }
        catch (InvalidOperationException e) { return (null, new(e.Message)); }

        // Invoice numbers must have no gaps, so they are handed out one at a time per outlet.
        await CreditNotes.LockAsync(db, outlet.Id);
        if (await Live(db, outlet.Id, order.Id) is { } raced) return (raced, null);
        var leftOut = await CreditNotes.LeftOutAsync(db, order.Id);
        var amounts = Billing.Remaining(order.Total, order.Tax, leftOut.Total, leftOut.Tax);
        if (amounts.Total == 0 && leftOut.Total > 0) return (null, new("Everything on this bill has been refunded, so there is nothing left to invoice."));
        var by = Clean(user.FindFirstValue(Claims.DisplayName), 80);
        if (link.Uses(outlet))
        {
            var bill = await link.IssueAsync(db, outlet, order, await CreditNotes.LeftOutAsync(db, order.Id, madeHere: true), name, address, taxId, req.Full, by, now);
            var copy = new Invoice
            {
                OutletId = outlet.Id, OrderId = order.Id, Kind = Enum.Parse<InvoiceKind>(bill.Kind), Status = InvoiceStatus.Issued, BillingId = bill.Id,
                Number = bill.Number, FiscalYear = bill.FiscalYear, Sequence = int.Parse(bill.Number[(bill.Number.LastIndexOf('/') + 1)..], CultureInfo.InvariantCulture),
                IssuedAt = bill.IssuedAt.ToUniversalTime(), IssuedByUserId = user.UserId(), SellerName = bill.SellerName, SellerAddress = bill.SellerAddress, SellerTaxId = bill.SellerPan,
                BuyerName = name, BuyerAddress = address, BuyerTaxId = taxId, Currency = order.Currency, Taxable = bill.Taxable, Tax = bill.Vat, Total = bill.Total,
                PrintCount = bill.PrintCount, IssuedByName = by, PaymentMethod = order.PaymentMethod,
            };
            db.Invoices.Add(copy);
            await db.SaveChangesAsync();
            // The invoice is made whatever happens to the credit notes: those are asked for again until they come.
            try { await CreditNotes.GiveAsync(db, copy, c, now, link); } catch (BillingLinkException) { }
            return (Show(copy, bill), null);
        }
        var series = await db.InvoiceSeries.FindAsync(outlet.Id, fy.Label);
        if (series is null) { series = new InvoiceSeries { OutletId = outlet.Id, FiscalYear = fy.Label }; db.InvoiceSeries.Add(series); }
        var seq = series.Next++;
        var inv = new Invoice
        {
            OutletId = outlet.Id, OrderId = order.Id, Kind = kind, Status = InvoiceStatus.Issued,
            Number = Invoicing.Number(outlet.Id, fy, seq), FiscalYear = fy.Label, Sequence = seq,
            IssuedAt = now, IssuedByUserId = user.UserId(),
            SellerName = outlet.LegalName ?? outlet.Name, SellerAddress = outlet.Address ?? outlet.City, SellerTaxId = outlet.TaxRegistration!,
            PlaceOfSupply = c.Code == "IN" ? outlet.Region : null,
            BuyerName = name, BuyerAddress = address, BuyerTaxId = taxId, BuyerState = state,
            Currency = order.Currency, Taxable = amounts.Total - amounts.Tax, Tax = amounts.Tax, Total = amounts.Total, PrintCount = 1,
            IssuedByName = by, PaymentMethod = order.PaymentMethod,
        };
        db.Invoices.Add(inv);
        await db.SaveChangesAsync();
        // The invoice is for the sale less what credit notes already took back, so money given back without one is taken off it now.
        await CreditNotes.GiveAsync(db, inv, c, now, link);
        return (inv, null);
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        const string route = "/api/outlets/{outletId:int}/orders/{orderId:int}/invoice";

        app.MapPost(route, async (int outletId, int orderId, IssueInvoice req, AppDb db, ClaimsPrincipal user, TimeProvider clock, BillingLink link) =>
        {
            var outlet = await db.Outlets.FindAsync(outletId);
            var order = await LoadOrder(db, outletId, orderId);
            if (outlet is null || order is null) return Results.NotFound();
            if (await Live(db, outletId, orderId) is { } existing) return Results.Ok(Build(existing, order));
            if (order.Status is OrderStatus.AwaitingPayment or OrderStatus.Cancelled)
                return Results.Problem("Only paid orders can get a tax invoice.", statusCode: 409);
            if (order.StayId is not null && order.Kind != OrderKind.StayBill)
                return Results.Problem("This bill was charged to a hotel room, so it goes on the guest's tax invoice at check-out.", statusCode: 409);
            if (order.Kind == OrderKind.TabRound)
                return Results.Problem("A table round is invoiced on the table's bill.", statusCode: 409);
            if (order.TaxPaidByPlatform)
                return Results.Problem($"{order.Channel} collects and pays the GST on this order, so it issues the customer's tax invoice.", statusCode: 409);
            await using var tx = await db.Database.BeginTransactionAsync();
            Invoice? inv;
            Refusal? error;
            try { (inv, error) = await CreateAsync(db, outlet, order, req, user, clock.GetUtcNow(), link); }
            catch (BillingLinkException e) { return e.Problem(); }
            if (error is not null) return error.Field ? Results.ValidationProblem(new Dictionary<string, string[]> { ["buyer"] = [error.Message] }, detail: error.Message) : Results.Problem(error.Message, statusCode: 409);
            await tx.CommitAsync();
            return Results.Created($"/api/outlets/{outletId}/orders/{orderId}/invoice", Build(inv!, order));
        }).WithTags("Invoices").ForOutlet(Roles.HotelRoles).AddEndpointFilter(OnlyGuestBills);

        app.MapGet(route, async (int outletId, int orderId, AppDb db, BillingLink link) =>
        {
            var order = await LoadOrder(db, outletId, orderId);
            var inv = order is null ? null : await Live(db, outletId, orderId);
            if (inv?.BillingId is int id)
                try { Show(inv, await link.GetAsync((await db.Outlets.FindAsync(outletId))!, id)); } catch (BillingLinkException) { }
            return inv is null ? Results.NotFound() : Results.Ok(Build(inv, order!));
        }).WithTags("Invoices").ForOutlet(Roles.HotelRoles).AddEndpointFilter(OnlyGuestBills);

        // Every reprint after the first is marked as a copy of the original.
        app.MapPost(route + "/print", async (int outletId, int orderId, AppDb db, ClaimsPrincipal user, TimeProvider clock, BillingLink link) =>
        {
            var order = await LoadOrder(db, outletId, orderId);
            var inv = order is null ? null : await Live(db, outletId, orderId);
            if (inv is null) return Results.NotFound();
            var (now, by) = (clock.GetUtcNow(), Clean(user.FindFirstValue(Claims.DisplayName), 80));
            if (inv.BillingId is int id)
            {
                BillingLink.Bill bill;
                try { bill = await link.PrintAsync((await db.Outlets.FindAsync(outletId))!, id, by); }
                catch (BillingLinkException e) { return e.Problem(); }
                await db.Invoices.Where(i => i.Id == inv.Id && i.PrintCount < bill.PrintCount).ExecuteUpdateAsync(s => s.SetProperty(i => i.PrintCount, bill.PrintCount)
                    .SetProperty(i => i.LastPrintedAt, now).SetProperty(i => i.LastPrintedBy, by));
                await db.Entry(inv).ReloadAsync();
                return Results.Ok(Build(Show(inv, bill), order!));
            }
            await db.Invoices.Where(i => i.Id == inv.Id).ExecuteUpdateAsync(s => s.SetProperty(i => i.PrintCount, i => i.PrintCount + 1)
                .SetProperty(i => i.LastPrintedAt, now).SetProperty(i => i.LastPrintedBy, by));
            await db.Entry(inv).ReloadAsync();
            return Results.Ok(Build(inv, order!));
        }).WithTags("Invoices").ForOutlet(Roles.HotelRoles).AddEndpointFilter(OnlyGuestBills);

        app.MapPost(route + "/cancel", async (int outletId, int orderId, CancelInvoice req, AppDb db, ClaimsPrincipal user, TimeProvider clock, BillingLink link) =>
        {
            var reason = Clean(req.Reason, 200);
            if (reason is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["Give a reason."] });
            var order = await LoadOrder(db, outletId, orderId);
            await using var tx = await db.Database.BeginTransactionAsync();
            await CreditNotes.LockAsync(db, outletId); // no refund may get a credit note in between
            var inv = order is null ? null : await Live(db, outletId, orderId);
            if (inv is null) return Results.NotFound();
            if (inv.BillingId is int id)
            {
                try
                {
                    // Credit notes still waiting go first, or cancelling would take their part back a second time.
                    await CreditNotes.GiveAsync(db, inv, Countries.Nepal, clock.GetUtcNow(), link);
                    var bill = await link.CancelAsync((await db.Outlets.FindAsync(outletId))!, id, reason, Clean(user.FindFirstValue(Claims.DisplayName), 80));
                    (inv.CancelledTotal, inv.CancelledTax) = (bill.CancelledTotal, bill.CancelledVat);
                    Show(inv, bill);
                }
                catch (BillingLinkException e)
                {
                    await tx.CommitAsync(); // keeps the credit notes that did come
                    return e.Problem();
                }
            }
            else
            {
                var left = await CreditNotes.RemainingAsync(db, inv);
                (inv.CancelledTotal, inv.CancelledTax) = (left.Total, left.Tax);
            }
            inv.Status = InvoiceStatus.Cancelled;
            inv.CancelReason = reason;
            inv.CancelledAt = clock.GetUtcNow();
            inv.CancelledByUserId = user.UserId();
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Ok(Build(inv, order!));
        }).WithTags("Invoices").ForOutlet(Roles.Manager);

        // Sales register for the accountant: every invoice number in the period, cancelled ones included.
        app.MapGet("/api/outlets/{outletId:int}/invoices", async (int outletId, string? fiscalYear, AppDb db) =>
        {
            var q = db.Invoices.Where(i => i.OutletId == outletId);
            if (!string.IsNullOrWhiteSpace(fiscalYear)) q = q.Where(i => i.FiscalYear == fiscalYear);
            var list = await q.OrderBy(i => i.FiscalYear).ThenBy(i => i.Sequence)
                .Select(i => new { i.Id, i.OrderId, i.Number, i.FiscalYear, i.Kind, i.Status, i.IssuedAt, i.BuyerName, i.BuyerTaxId,
                    i.Currency, i.Taxable, i.Tax, i.Total, i.CancelReason })
                .ToListAsync();
            return Results.Ok(list);
        }).WithTags("Invoices").ForOutlet(Roles.Manager);
    }
}
