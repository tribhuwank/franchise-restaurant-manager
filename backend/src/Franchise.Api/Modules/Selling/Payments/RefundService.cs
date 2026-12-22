using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public class RefundException(string message, int status = 409) : Exception(message)
{
    public int Status => status;
}

/// <summary>
/// Gives money back on a paid order. The refund is saved first, so two managers can't refund the same money twice,
/// then sent to the provider when it has a refund API. Anything else (cash, card, eSewa, Fonepay) staff hand back themselves.
/// </summary>
public sealed class RefundService(AppDb db, PaymentService payments, TimeProvider clock, ILogger<RefundService> log, Settings settings)
{
    /// <summary>What is left to refund on an order: paid money less refunds that haven't failed.</summary>
    public async Task<(Payment? Paid, decimal Left)> RefundableAsync(int orderId, CancellationToken ct = default)
    {
        var paid = await db.Payments.Where(p => p.OrderId == orderId && p.Status == PaymentStatus.Paid).OrderByDescending(p => p.Id).FirstOrDefaultAsync(ct);
        if (paid is null) return (null, 0);
        var refunded = await db.Refunds.Where(r => r.OrderId == orderId && r.Status != RefundStatus.Failed).SumAsync(r => (decimal?)r.Amount, ct) ?? 0;
        return (paid, paid.Amount - refunded);
    }

    /// <param name="toWallet">Pay the refund into the member's Nepali Grains wallet instead of back the way they paid.</param>
    public async Task<Refund> RefundAsync(Order order, decimal? amount, string reason, int userId, CancellationToken ct = default, bool toWallet = false)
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

            if (toWallet && paid.Method != Wallets.Method)
            {
                if (order.CustomerId is not int member) throw new RefundException("Only a loyalty member's bill can be refunded into a wallet.", 400);
                if (paid.Method == CreditAccounts.Method) throw new RefundException("A bill on a khata is taken off the khata.", 400);
                if (paid.Method == GiftCards.Method) throw new RefundException("A gift card bill is refunded back onto the gift card.", 400);
                var c = await db.Customers.FindAsync([member], ct);
                if (c is not null && c.WalletBalance + want > Wallets.MaxBalance(settings, c.CountryCode))
                    throw new RefundException($"The wallet can only take {Invoicing.Money(Math.Max(0, Wallets.MaxBalance(settings, c.CountryCode) - c.WalletBalance))} {order.Currency} more. Refund the usual way.", 400);
            }
            if (order.StayId is int stayId && order.Kind != OrderKind.StayBill)
            {
                if (toWallet) throw new RefundException("A bill on a room is taken off the guest's hotel bill.", 400);
                await Stays.HoldAsync(db, stayId, ct);
                if (await Stays.RefundProblemAsync(db, stayId) is { } why) throw new RefundException(why);
            }
            var method = toWallet ? Wallets.Method : paid.Method;
            var gateway = payments.Gateway(method);
            refund = new Refund
            {
                OutletId = order.OutletId, OrderId = order.Id, PaymentId = paid.Id, Method = method, Amount = want, Currency = order.Currency,
                Status = RefundStatus.Pending, Reason = reason, ByProvider = gateway is { CanRefund: true },
                CreatedByUserId = userId, CreatedAt = clock.GetUtcNow(),
            };
            db.Refunds.Add(refund);
            await db.SaveChangesAsync(ct);
            // Off the guest's bill in the same moment, while check-out can't start.
            if (order.StayId is int onStay)
            {
                (refund.Status, refund.ProcessedAt) = (RefundStatus.Processed, clock.GetUtcNow());
                await Stays.RefundAsync(db, refund, onStay, refund.ProcessedAt.Value, ct);
            }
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
        else if (refund.Status == RefundStatus.Pending)
        {
            // Staff hand the money back now (cash drawer, card terminal, or the wallet's merchant portal); a gift card or wallet gets it back on the card or wallet.
            refund.Status = RefundStatus.Processed;
            refund.ProcessedAt = clock.GetUtcNow();
            if (paid.Method == GiftCards.Method) await GiftCards.RefundAsync(db, refund, refund.ProcessedAt.Value, ct);
            else if (refund.Method == CreditAccounts.Method) await CreditAccounts.RefundAsync(db, refund, refund.ProcessedAt.Value, ct);
            else if (refund.Method == Wallets.Method && order.CustomerId is int cid) await Wallets.RefundAsync(db, refund, cid, refund.ProcessedAt.Value, ct);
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

    /// <summary>Gives a hotel guest money back after check-out, by any method, with a credit note against the stay's tax invoice.</summary>
    public async Task<Refund> RefundStayAsync(Order bill, decimal amount, string method, string reason, int userId, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(3, {bill.Id})", ct);
        var (paid, left) = await RefundableAsync(bill.Id, ct);
        var want = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (want <= 0) throw new RefundException("Enter an amount above zero.", 400);
        if (paid is null || want > left) throw new RefundException($"Only {Invoicing.Money(left)} {bill.Currency} is left to refund.", 400);
        var now = clock.GetUtcNow();
        var refund = new Refund { OutletId = bill.OutletId, OrderId = bill.Id, PaymentId = paid.Id, Method = method, Amount = want, Currency = bill.Currency,
            Status = RefundStatus.Processed, Reason = reason, CreatedByUserId = userId, CreatedAt = now, ProcessedAt = now };
        db.Refunds.Add(refund);
        await db.SaveChangesAsync(ct);
        if (method == CreditAccounts.Method) await CreditAccounts.RefundAsync(db, refund, now, ct);
        await CreditNoteAsync(refund, Countries.All.Values.Single(c => c.Currency == bill.Currency), ct);
        await tx.CommitAsync(ct);
        return refund;
    }

    /// <summary>
    /// An invoiced order gets a numbered credit note for the refund, with the tax share worked out from the invoice and the credit notes already given.
    /// A refund of only the tip takes nothing off the invoice, so it gets none.
    /// </summary>
    async Task CreditNoteAsync(Refund refund, CountryRules country, CancellationToken ct)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.OrderId == refund.OrderId && i.Status == InvoiceStatus.Issued, ct);
        if (invoice is null) return;
        var local = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(country.TimeZone)).DateTime);
        var fy = Invoicing.FiscalYearOf(country, local);
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(2, {refund.OutletId})", ct);
        var earlier = await db.Refunds.Where(r => r.OutletId == refund.OutletId && r.CreditNoteFor == invoice.Number && r.Id != refund.Id && r.Status != RefundStatus.Failed)
            .Select(r => new { Total = r.CreditNoteTotal ?? (r.Amount < invoice.Total ? r.Amount : invoice.Total), Tax = r.CreditNoteTax ?? 0 }).ToListAsync(ct);
        var credit = Billing.CreditNote(invoice.Total, invoice.Tax, earlier.Sum(r => r.Total), earlier.Sum(r => r.Tax), refund.Amount);
        if (credit.Total == 0) return;
        var key = "CN" + fy.Label;
        var series = await db.InvoiceSeries.FindAsync([refund.OutletId, key], ct);
        if (series is null) { series = new InvoiceSeries { OutletId = refund.OutletId, FiscalYear = key }; db.InvoiceSeries.Add(series); }
        refund.CreditNoteNumber = $"{refund.OutletId}/C{fy.Code}/{series.Next++:D5}";
        refund.CreditNoteFor = invoice.Number;
        (refund.CreditNoteTotal, refund.CreditNoteTax) = (credit.Total, credit.Tax);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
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
