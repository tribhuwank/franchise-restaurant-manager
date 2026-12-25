using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

/// <param name="ToWallet">Pay it into the member's Nepali Grains wallet instead of back the way they paid.</param>
public record NewRefund(decimal? Amount, string Reason, bool ToWallet = false);
public record RefundDto(int Id, int OrderId, string Method, decimal Amount, string Currency, RefundStatus Status, string Reason, bool ByProvider,
    /// <summary>What staff should do now, in a sentence.</summary>
    string Instruction, string? ProviderRefundId, string? Error, DateTimeOffset CreatedAt, DateTimeOffset? ProcessedAt,
    string? CreditNoteNumber, string? CreditNoteFor, decimal? CreditNoteTax,
    /// <summary>Refund slip or credit note, 42 characters wide.</summary>
    string Text,
    /// <summary>How much of the invoice the credit note takes back. The rest of the refund was a tip.</summary>
    decimal? CreditNoteTotal = null,
    /// <summary>When the credit note was made: later than the refund when the tax invoice was.</summary>
    DateTimeOffset? CreditNoteAt = null,
    /// <summary>Staff still have to say they sent or handed over the money.</summary>
    bool NeedsConfirm = false, DateTimeOffset? HandedBackAt = null);
public record RefundSummaryDto(decimal Paid, decimal Refunded, decimal Left, string Currency, IReadOnlyList<RefundDto> Refunds);

public static class Refunds
{
    public static RefundDto ToDto(Refund r, Outlet outlet, Order order, Invoice? invoice)
    {
        var amount = $"{Invoicing.Money(r.Amount)} {r.Currency}";
        var instruction = r.Status switch
        {
            RefundStatus.Failed => $"The refund didn't go through: {r.LastError} Nothing was paid back.",
            RefundStatus.Pending => $"{r.Method} is sending {amount} back to the customer. This updates by itself when it's done.",
            _ when r.ByProvider => $"{r.Method} has sent {amount} back to the customer.",
            _ => r.Method switch
            {
                "Cash" => $"Give {amount} back from the cash drawer.",
                "Card" => $"Refund {amount} on the card terminal.",
                GiftCards.Method => $"{amount} has gone back on the customer's gift card.",
                CreditAccounts.Method => $"{amount} has been taken off the customer's khata.",
                Stays.Method => $"{amount} has been taken off the guest's hotel bill.",
                OwnQr.Method => $"Send {amount} back to the customer from the outlet's own bank or wallet app.",
                Wallets.Method => $"{amount} has gone into the customer's {Brand.Name} wallet.",
                _ => $"Send {amount} back to the customer from the {r.Method} merchant portal.",
            },
        };
        var dto = new RefundDto(r.Id, r.OrderId, r.Method, r.Amount, r.Currency, r.Status, r.Reason, r.ByProvider, instruction,
            r.ProviderRefundId, r.LastError, r.CreatedAt, r.ProcessedAt, r.CreditNoteNumber, r.CreditNoteFor, r.CreditNoteTax, "",
            r.CreditNoteTax is null ? null : r.CreditNoteTotal ?? r.Amount, r.CreditNoteAt,
            RefundStatusOf.AwaitsStaff(r, order), r.HandedBackAt);
        return dto with { Text = ToText(dto, outlet, order, invoice) };
    }

    static string ToText(RefundDto r, Outlet outlet, Order order, Invoice? invoice)
    {
        const int W = Receipts.Width;
        var c = Countries.Get(outlet.CountryCode);
        var sb = new StringBuilder();
        void Center(string? s) { if (!string.IsNullOrWhiteSpace(s)) sb.AppendLine(s.Length >= W ? s[..W] : s.PadLeft((W + s.Length) / 2)); }
        void Pair(string l, string v) => sb.AppendLine(l.PadRight(Math.Max(W - v.Length, l.Length + 1)) + v);
        var rule = new string('-', W);
        var at = r.CreditNoteAt ?? r.ProcessedAt ?? r.CreatedAt;
        var local = TimeZoneInfo.ConvertTime(at, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone));

        Center(r.CreditNoteNumber is null ? "REFUND" : "CREDIT NOTE");
        Center(invoice?.SellerName ?? outlet.LegalName ?? outlet.Name);
        if (!string.IsNullOrWhiteSpace(invoice?.SellerTaxId ?? outlet.TaxRegistration)) Center($"{c.TaxRegistrationLabel}: {invoice?.SellerTaxId ?? outlet.TaxRegistration}");
        sb.AppendLine(rule);
        if (r.CreditNoteNumber is not null) { Pair("Credit note no.", r.CreditNoteNumber); Pair("Against invoice", r.CreditNoteFor!); }
        Pair("Order", $"#{order.Number}");
        Pair("Date", local.ToString("dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture));
        if (BikramSambat.Miti(c, at) is { } miti) Pair("Miti", miti);
        if (invoice?.BuyerName is not null) sb.AppendLine($"Buyer: {invoice.BuyerName}"[..Math.Min(W, 7 + invoice.BuyerName.Length)]);
        if (invoice?.BuyerTaxId is not null) Pair($"Buyer {c.TaxRegistrationLabel}", invoice.BuyerTaxId);
        sb.AppendLine(rule);
        if (r.CreditNoteTax is decimal tax)
        {
            var total = r.CreditNoteTotal ?? r.Amount;
            Pair("Taxable value", Invoicing.Money(total - tax));
            if (c.Code == "IN")
            {
                var half = Math.Round(tax / 2, 2, MidpointRounding.AwayFromZero);
                Pair("CGST 2.5%", Invoicing.Money(half));
                Pair("SGST 2.5%", Invoicing.Money(tax - half));
            }
            else Pair($"{c.TaxName} {c.TaxRate * 100:0.##}%", Invoicing.Money(tax));
            if (r.Amount > total) Pair("Tip, not on invoice", Invoicing.Money(r.Amount - total));
        }
        Pair($"Refund {r.Currency}", Invoicing.Money(r.Amount));
        Pair("Paid back by", r.Method);
        var reason = $"Reason: {r.Reason}";
        for (var i = 0; i < reason.Length; i += W) sb.AppendLine(reason.Substring(i, Math.Min(W, reason.Length - i)));
        if (r.Status != RefundStatus.Processed) sb.AppendLine($"Status: {r.Status}");
        sb.AppendLine(rule);
        sb.AppendLine();
        sb.AppendLine("Authorised signatory");
        return sb.ToString();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/orders/{orderId:int}/refunds").WithTags("Refunds").ForOutlet(Roles.Manager);

        g.MapGet("", async (int outletId, int orderId, AppDb db, RefundService svc) =>
        {
            var outlet = await db.Outlets.FindAsync(outletId);
            var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == orderId && o.OutletId == outletId);
            if (outlet is null || order is null) return Results.NotFound();
            return Results.Ok(await Summary(db, svc, outlet, order));
        });

        g.MapPost("", async (int outletId, int orderId, NewRefund req, AppDb db, RefundService svc, ClaimsPrincipal user, HttpContext http) =>
        {
            http.AuditNote($"{(req.Amount is null ? "full" : req.Amount.ToString())}{(req.ToWallet ? " to wallet" : "")}: {req.Reason}");
            var reason = string.IsNullOrWhiteSpace(req.Reason) ? null : req.Reason.Trim()[..Math.Min(req.Reason.Trim().Length, 200)];
            if (reason is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["Give a reason for the refund."] });
            var outlet = await db.Outlets.FindAsync(outletId);
            var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == orderId && o.OutletId == outletId);
            if (outlet is null || order is null) return Results.NotFound();
            try
            {
                var refund = await svc.RefundAsync(order, req.Amount, reason, user.UserId(), toWallet: req.ToWallet);
                var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.OrderId == orderId && i.Status == InvoiceStatus.Issued);
                return Results.Ok(ToDto(refund, outlet, order, invoice));
            }
            catch (RefundException e) { return Results.Problem(e.Message, statusCode: e.Status); }
        });

        // Staff sent it from the merchant portal or handed it over: only now is the customer told it was returned.
        g.MapPost("/{refundId:int}/sent", async (int outletId, int orderId, int refundId, AppDb db, ClaimsPrincipal user, HttpContext http, TimeProvider clock) =>
        {
            var outlet = await db.Outlets.FindAsync(outletId);
            var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == orderId && o.OutletId == outletId);
            var refund = await db.Refunds.SingleOrDefaultAsync(r => r.Id == refundId && r.OrderId == orderId);
            if (outlet is null || order is null || refund is null) return Results.NotFound();
            if (refund.HandedBackAt is null)
            {
                if (!RefundStatusOf.AwaitsStaff(refund, order)) return Results.Conflict("There is nothing to confirm on this refund.");
                (refund.HandedBackAt, refund.HandedBackByUserId) = (clock.GetUtcNow(), user.UserId());
                await db.SaveChangesAsync();
                http.AuditNote($"#{order.Number} {refund.Amount} {refund.Currency} by {refund.Method} sent back");
            }
            var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.OrderId == orderId && i.Status == InvoiceStatus.Issued);
            return Results.Ok(ToDto(refund, outlet, order, invoice));
        });

        app.MapGet("/api/outlets/{outletId:int}/refunds-due", async (int outletId, AppDb db, TimeProvider clock) =>
            await RefundReminders.DueAsync(db, outletId, clock.GetUtcNow())).WithTags("Refunds").ForOutlet(Roles.Manager);
    }

    public static async Task<RefundSummaryDto> Summary(AppDb db, RefundService svc, Outlet outlet, Order order)
    {
        var (paid, left) = await svc.RefundableAsync(order.Id);
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.OrderId == order.Id && i.Status == InvoiceStatus.Issued);
        var list = await db.Refunds.Where(r => r.OrderId == order.Id).OrderBy(r => r.Id).ToListAsync();
        return new RefundSummaryDto(paid?.Amount ?? 0, list.Where(r => r.Status != RefundStatus.Failed).Sum(r => r.Amount), left, order.Currency,
            list.Select(r => ToDto(r, outlet, order, invoice)).ToList());
    }

    /// <summary>
    /// Razorpay webhooks. Set the URL to {PublicBaseUrl}/webhooks/razorpay with events qr_code.credited, refund.processed and
    /// refund.failed, and put the same secret in Payments:Razorpay:WebhookSecret. A paid QR code is checked with Razorpay's
    /// API before the order goes to the kitchen, so a forged body can do nothing even if the secret leaked.
    /// </summary>
    public static void MapWebhooks(IEndpointRouteBuilder app)
    {
        app.MapPost("/webhooks/razorpay", async (HttpRequest http, AppDb db, PaymentService payments, RefundService refunds, PaymentOptions options, ILoggerFactory logs) =>
        {
            using var reader = new StreamReader(http.Body, Encoding.UTF8);
            var body = await reader.ReadToEndAsync();
            if (!RazorpayUpiGateway.ValidSignature(body, http.Headers["X-Razorpay-Signature"], options.Razorpay.WebhookSecret))
                return Results.Unauthorized();
            JsonElement root;
            try { root = JsonDocument.Parse(body).RootElement; } catch (JsonException) { return Results.BadRequest(); }
            var ev = root.TryGetProperty("event", out var e) ? e.GetString() : null;
            string? Id(string entity) =>
                root.TryGetProperty("payload", out var p) && p.TryGetProperty(entity, out var x) && x.TryGetProperty("entity", out var en) && en.TryGetProperty("id", out var id)
                    ? id.GetString() : null;

            switch (ev)
            {
                case "qr_code.credited" when Id("qr_code") is { } qr:
                    var payment = await db.Payments.FirstOrDefaultAsync(p => p.ProviderReference == qr && p.Method == "UPI");
                    if (payment is not null) await payments.CheckAsync(payment);
                    break;
                case "refund.processed" or "refund.failed" when Id("refund") is { } rid:
                    await refunds.SettleAsync(rid, ev == "refund.processed", null);
                    break;
                default:
                    logs.CreateLogger("Webhooks").LogInformation("Ignored Razorpay event {Event}", ev);
                    break;
            }
            return Results.Ok();
        }).ExcludeFromDescription().AllowAnonymous();
    }
}
