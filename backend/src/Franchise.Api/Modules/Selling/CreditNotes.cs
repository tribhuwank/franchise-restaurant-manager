using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

/// <summary>Numbered credit notes: what a refund takes back off a tax invoice.</summary>
public static class CreditNotes
{
    /// <summary>Holds everyone else off this outlet's invoice and credit note numbers until the transaction ends.</summary>
    public static Task LockAsync(AppDb db, int outletId, CancellationToken ct = default) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(2, {outletId})", ct);

    /// <summary>
    /// Gives every refund on the invoice's order its credit note, if it hasn't one: the refund just made, and any made before the invoice was.
    /// The tax share is worked out from the invoice and the credit notes the order already has, also those on an invoice that was cancelled and made again.
    /// A refund of only the tip takes nothing off the invoice, so it gets none. Call it inside a transaction, after <see cref="LockAsync"/>.
    /// </summary>
    /// <param name="refundId">The refund being made now. Others still on their way to the provider are left to their own call.</param>
    public static async Task GiveAsync(AppDb db, Invoice invoice, CountryRules country, DateTimeOffset now, int? refundId = null, CancellationToken ct = default)
    {
        var refunds = await db.Refunds.Where(r => r.OrderId == invoice.OrderId && r.Status != RefundStatus.Failed).OrderBy(r => r.Id).ToListAsync(ct);
        var given = refunds.Where(r => r.CreditNoteNumber is not null).ToList();
        var total = given.Sum(r => r.CreditNoteTotal ?? Math.Min(r.Amount, invoice.Total));
        var tax = given.Sum(r => r.CreditNoteTax ?? 0);
        var waiting = refunds.Where(r => r.CreditNoteNumber is null && (r.Id == refundId || r.Status == RefundStatus.Processed || r.ProviderRefundId is not null));
        foreach (var refund in waiting)
        {
            var credit = Billing.CreditNote(invoice.Total, invoice.Tax, total, tax, refund.Amount);
            if (credit.Total == 0) continue;
            (total, tax) = (total + credit.Total, tax + credit.Tax);
            var fy = Invoicing.FiscalYearOf(country, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(country.TimeZone)).DateTime));
            var key = "CN" + fy.Label;
            var series = await db.InvoiceSeries.FindAsync([invoice.OutletId, key], ct);
            if (series is null) { series = new InvoiceSeries { OutletId = invoice.OutletId, FiscalYear = key }; db.InvoiceSeries.Add(series); }
            refund.CreditNoteNumber = $"{invoice.OutletId}/C{fy.Code}/{series.Next++:D5}";
            refund.CreditNoteFor = invoice.Number;
            refund.CreditNoteAt = now;
            (refund.CreditNoteTotal, refund.CreditNoteTax) = (credit.Total, credit.Tax);
        }
        await db.SaveChangesAsync(ct);
    }
}
