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
    /// The tax share is worked out from the invoice and the credit notes it already has.
    /// A refund of only the tip takes nothing off the invoice, so it gets none. Call it inside a transaction, after <see cref="LockAsync"/>.
    /// </summary>
    /// <param name="link">Asked for the credit note when the billing server made the invoice; <see cref="BillingLinkException"/> when it can't.</param>
    /// <param name="refundId">The refund being made now. Others still on their way to the provider are left to their own call.</param>
    public static async Task GiveAsync(AppDb db, Invoice invoice, CountryRules country, DateTimeOffset now, BillingLink link, int? refundId = null, CancellationToken ct = default)
    {
        var refunds = await db.Refunds.Where(r => r.OrderId == invoice.OrderId && r.Status != RefundStatus.Failed).OrderBy(r => r.Id).ToListAsync(ct);
        var (total, tax) = Sum(refunds.Where(r => r.CreditNoteFor == invoice.Number), invoice.Total);
        // Credit notes on an earlier, cancelled invoice for the sale were left out of this one. Not so for invoices cancelled before the app
        // kept how much was cancelled: this one is for the whole sale then, so those credit notes count against it.
        var before = Sum(refunds.Where(r => r.CreditNoteNumber is not null && r.CreditNoteFor != invoice.Number), invoice.Total);
        var leftOut = await LeftOutAsync(db, invoice.OrderId, ct);
        (total, tax) = (total + Math.Max(before.Total - leftOut.Total, 0), tax + Math.Max(before.Tax - leftOut.Tax, 0));
        var waiting = refunds.Where(r => r.CreditNoteNumber is null && (r.Id == refundId || r.Status == RefundStatus.Processed || r.ProviderRefundId is not null));
        // A credit note at the billing server is final, so there it waits until the money is really on its way back.
        if (invoice.BillingId is not null) waiting = waiting.Where(r => r.Status == RefundStatus.Processed);
        var outlet = invoice.BillingId is null ? null : await db.Outlets.FindAsync([invoice.OutletId], ct);
        foreach (var refund in waiting)
        {
            var credit = Billing.CreditNote(invoice.Total, invoice.Tax, total, tax, refund.Amount);
            if (credit.Total == 0) continue;
            (total, tax) = (total + credit.Total, tax + credit.Tax);
            if (invoice.BillingId is int bill)
            {
                var note = await link.CreditAsync(outlet!, bill, refund, ct);
                if (note.Number is null) continue;
                (refund.CreditNoteNumber, refund.CreditNoteFor, refund.CreditNoteAt) = (note.Number, invoice.Number, note.IssuedAt?.ToUniversalTime() ?? now);
                (refund.CreditNoteTotal, refund.CreditNoteTax) = (note.Total, note.Vat);
                await db.SaveChangesAsync(ct);
                continue;
            }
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

    static CreditAmounts Sum(IEnumerable<Refund> notes, decimal invoiceTotal)
    {
        var list = notes.ToList();
        return new(list.Sum(r => r.CreditNoteTotal ?? Math.Min(r.Amount, invoiceTotal)), list.Sum(r => r.CreditNoteTax ?? 0));
    }

    /// <summary>What an invoice comes to after its credit notes. Call it after <see cref="LockAsync"/>.</summary>
    public static async Task<CreditAmounts> RemainingAsync(AppDb db, Invoice invoice, CancellationToken ct = default)
    {
        var notes = Sum(await db.Refunds.Where(r => r.OrderId == invoice.OrderId && r.CreditNoteFor == invoice.Number && r.Status != RefundStatus.Failed).ToListAsync(ct), invoice.Total);
        return Billing.Remaining(invoice.Total, invoice.Tax, notes.Total, notes.Tax);
    }

    /// <summary>
    /// What a new invoice for a sale leaves out: the part of its cancelled invoices that wasn't cancelled, because credit notes had already taken it back.
    /// </summary>
    public static async Task<CreditAmounts> LeftOutAsync(AppDb db, int orderId, CancellationToken ct = default, bool madeHere = false)
    {
        var cancelled = await db.Invoices.Where(i => i.OrderId == orderId && i.Status == InvoiceStatus.Cancelled && i.CancelledTotal != null && (!madeHere || i.BillingId == null))
            .Select(i => new { Total = i.Total - i.CancelledTotal!.Value, Tax = i.Tax - (i.CancelledTax ?? 0) }).ToListAsync(ct);
        return new(cancelled.Sum(i => i.Total), cancelled.Sum(i => i.Tax));
    }
}
