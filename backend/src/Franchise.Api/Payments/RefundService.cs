using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Features;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Payments;

public class RefundException(string message, int status = 409) : Exception(message)
{
    public int Status => status;
}

/// <summary>
/// Gives money back on a paid order. The refund is saved first, so two managers can't refund the same money twice,
/// then sent to the provider when it has a refund API. Anything else (cash, card, eSewa, Fonepay) staff hand back themselves.
/// </summary>
public sealed class RefundService(AppDb db, PaymentService payments, TimeProvider clock, ILogger<RefundService> log)
{
    /// <summary>What is left to refund on an order: paid money less refunds that haven't failed.</summary>
    public async Task<(Payment? Paid, decimal Left)> RefundableAsync(int orderId, CancellationToken ct = default)
    {
        var paid = await db.Payments.Where(p => p.OrderId == orderId && p.Status == PaymentStatus.Paid).OrderByDescending(p => p.Id).FirstOrDefaultAsync(ct);
        if (paid is null) return (null, 0);
        var refunded = await db.Refunds.Where(r => r.OrderId == orderId && r.Status != RefundStatus.Failed).SumAsync(r => (decimal?)r.Amount, ct) ?? 0;
        return (paid, paid.Amount - refunded);
    }

    public async Task<Refund> RefundAsync(Order order, decimal? amount, string reason, int userId, CancellationToken ct = default)
    {
        var country = Countries.All.Values.Single(c => c.Currency == order.Currency);
        Refund refund;
        Payment paid;
        decimal left;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            // One refund at a time per order, so the amount left is always right.
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(3, {order.Id})", ct);
            var (p, l) = await RefundableAsync(order.Id, ct);
            if (p is null) throw new RefundException("This order hasn't been paid, so there is nothing to refund.");
            (paid, left) = (p, l);
            var want = Math.Round(amount ?? left, 2, MidpointRounding.AwayFromZero);
            if (want <= 0) throw new RefundException(left <= 0 ? "This order has already been refunded in full." : "Enter an amount above zero.", left <= 0 ? 409 : 400);
            if (want > left) throw new RefundException($"Only {Invoicing.Money(left)} {order.Currency} is left to refund.", 400);

            var gateway = payments.Gateway(paid.Method);
            refund = new Refund
            {
                OutletId = order.OutletId, OrderId = order.Id, PaymentId = paid.Id, Method = paid.Method, Amount = want, Currency = order.Currency,
                Status = RefundStatus.Pending, Reason = reason, ByProvider = gateway is { CanRefund: true },
                CreatedByUserId = userId, CreatedAt = clock.GetUtcNow(),
            };
            db.Refunds.Add(refund);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        var full = refund.Amount == paid.Amount;
        if (refund.ByProvider)
        {
            RefundResult r;
            try { r = await payments.Gateway(paid.Method)!.RefundAsync(paid, refund.Amount, full, ct); }
            catch (Exception e) when (e is PaymentException or HttpRequestException or TaskCanceledException)
            {
                log.LogWarning(e, "Refund {RefundId} failed", refund.Id);
                r = new RefundResult(RefundState.Failed, Detail: e is PaymentException ? e.Message : $"Couldn't reach {paid.Method}. Try again.");
            }
            refund.ProviderRefundId = r.ProviderRefundId;
            refund.LastError = r.Detail;
            refund.Status = r.State switch { RefundState.Processed => RefundStatus.Processed, RefundState.Failed => RefundStatus.Failed, _ => RefundStatus.Pending };
            if (refund.Status == RefundStatus.Processed) refund.ProcessedAt = clock.GetUtcNow();
        }
        else
        {
            // Staff hand the money back now (cash drawer, card terminal, or the wallet's merchant portal); a gift card gets it back on the card.
            refund.Status = RefundStatus.Processed;
            refund.ProcessedAt = clock.GetUtcNow();
            if (paid.Method == GiftCards.Method) await GiftCards.RefundAsync(db, refund, refund.ProcessedAt.Value, ct);
        }
        await db.SaveChangesAsync(ct);
        if (refund.Status == RefundStatus.Failed) return refund;

        await CreditNoteAsync(refund, country, ct);
        var cancels = refund.Amount == left && left == paid.Amount && order.Status == OrderStatus.New;
        if (!cancels) await Loyalty.ReverseAsync(db, order, refund.Amount, paid.Amount, all: refund.Amount == left, clock.GetUtcNow(), ct);

        // A full refund before the kitchen has started cancels the order and puts its ingredients back.
        if (cancels)
        {
            var loaded = await db.Orders.Include(o => o.Lines).SingleAsync(o => o.Id == order.Id, ct);
            await payments.CancelAsync(loaded, ct);
        }
        return refund;
    }

    /// <summary>An invoiced order gets a numbered credit note for the refund, with the tax share worked out from the invoice.</summary>
    async Task CreditNoteAsync(Refund refund, CountryRules country, CancellationToken ct)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.OrderId == refund.OrderId && i.Status == InvoiceStatus.Issued, ct);
        if (invoice is null) return;
        var local = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(country.TimeZone)).DateTime);
        var fy = Invoicing.FiscalYearOf(country, local);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(2, {refund.OutletId})", ct);
        var key = "CN" + fy.Label;
        var series = await db.InvoiceSeries.FindAsync([refund.OutletId, key], ct);
        if (series is null) { series = new InvoiceSeries { OutletId = refund.OutletId, FiscalYear = key }; db.InvoiceSeries.Add(series); }
        refund.CreditNoteNumber = $"{refund.OutletId}/C{fy.Code}/{series.Next++:D5}";
        refund.CreditNoteFor = invoice.Number;
        // A tip is not on the invoice, so only the part of a refund up to the invoice total carries tax back.
        refund.CreditNoteTax = invoice.Total == 0 ? 0 : Math.Round(Math.Min(refund.Amount, invoice.Total) * invoice.Tax / invoice.Total, 2, MidpointRounding.AwayFromZero);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Records what the provider later said about a refund that was still going through.</summary>
    public async Task<bool> SettleAsync(string providerRefundId, bool processed, string? detail, CancellationToken ct = default)
    {
        var refund = await db.Refunds.FirstOrDefaultAsync(r => r.ProviderRefundId == providerRefundId, ct);
        if (refund is null || refund.Status != RefundStatus.Pending) return false;
        refund.Status = processed ? RefundStatus.Processed : RefundStatus.Failed;
        refund.LastError = processed ? null : detail ?? "The provider couldn't complete the refund.";
        if (processed) refund.ProcessedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return true;
    }
}
