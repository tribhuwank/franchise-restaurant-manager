using static Franchise.Money.Tests.Bills;

namespace Franchise.Money.Tests;

/// <summary>Money given back on an invoiced bill: the credit notes must take back exactly the VAT that was charged, however the refund is cut up.</summary>
public class CreditNoteTests
{
    /// <summary>A bill, the tip paid on top of it, and refunds that together give everything back.</summary>
    static readonly Gen<(BillTotals Bill, decimal Tip, List<decimal> Refunds)> Refunded =
        from c in Country
        from p in Paisa
        from tip in Gen.OneOf(Gen.Const(0L), Gen.Long[1, 500].Select(r => r * 100))
        from cuts in Gen.Long[0, 1_000_000].Array[0, 6]
        let bill = Billing.Calculate(c, p.Rupees())
        let paid = (long)((bill.Total * 100) + tip)
        let points = cuts.Select(x => x * paid / 1_000_000).Append(0).Append(paid).Distinct().Order().ToList()
        select (bill, tip.Rupees(), points.Zip(points.Skip(1), (a, b) => (b - a).Rupees()).ToList());

    static List<CreditAmounts> Notes(BillTotals bill, IEnumerable<decimal> refunds)
    {
        var notes = new List<CreditAmounts>();
        foreach (var r in refunds) notes.Add(Billing.CreditNote(bill.Total, bill.Tax, notes.Sum(n => n.Total), notes.Sum(n => n.Tax), r));
        return notes;
    }

    [Fact]
    public void Refunding_everything_in_pieces_takes_back_exactly_the_invoice_and_its_tax() =>
        Refunded.Sample(x =>
        {
            var notes = Notes(x.Bill, x.Refunds);
            Assert.Equal(x.Bill.Total, notes.Sum(n => n.Total));
            Assert.Equal(x.Bill.Tax, notes.Sum(n => n.Tax));
        }, iter: Cases);

    [Fact]
    public void After_every_refund_the_tax_taken_back_is_the_fair_share_to_the_nearest_paisa() =>
        Refunded.Sample(x =>
        {
            decimal total = 0, tax = 0;
            foreach (var (note, refund) in Notes(x.Bill, x.Refunds).Zip(x.Refunds))
            {
                Assert.True(note.Total >= 0 && note.Total <= refund);
                Assert.True(note.Tax >= 0 && note.Tax <= note.Total && note.Tax.Whole());
                (total, tax) = (total + note.Total, tax + note.Tax);
                Assert.True(total <= x.Bill.Total);
                Assert.Equal(Nearest((long)(total * 100) * (long)(x.Bill.Tax * 100), (long)(x.Bill.Total * 100)).Rupees(), tax);
            }
        }, iter: Cases);

    [Fact]
    public void Cancelling_and_invoicing_again_after_every_refund_still_takes_back_exactly_the_bill_and_its_tax() =>
        Refunded.Sample(x =>
        {
            decimal credited = 0, tax = 0;
            var invoice = new CreditAmounts(x.Bill.Total, x.Bill.Tax);
            foreach (var refund in x.Refunds)
            {
                var note = Billing.CreditNote(invoice.Total, invoice.Tax, 0, 0, refund);
                (credited, tax) = (credited + note.Total, tax + note.Tax);
                var left = Billing.Remaining(invoice.Total, invoice.Tax, note.Total, note.Tax);
                Assert.Equal(invoice, new CreditAmounts(note.Total + left.Total, note.Tax + left.Tax)); // the books for this invoice are at zero
                Assert.True(left.Tax >= 0 && left.Tax <= left.Total);
                invoice = left;
            }
            Assert.Equal((x.Bill.Total, x.Bill.Tax), (credited, tax));
            Assert.Equal(new CreditAmounts(0, 0), invoice);
        }, iter: Cases);

    [Fact]
    public void A_tip_given_back_after_the_bill_carries_no_tax() =>
        Assert.Equal(new CreditAmounts(0, 0), Billing.CreditNote(113, 13, 113, 13, 50));

    [Fact]
    public void A_free_bill_has_nothing_to_credit() => Assert.Equal(new CreditAmounts(0, 0), Billing.CreditNote(0, 0, 0, 0, 20));

    [Theory] // Credit notes from before this rule could be a paisa or a whole tip out. The next one never makes it worse.
    [InlineData(100, 11.50, 100, 13.20, 10, 0, 0)]
    [InlineData(100, 11.50, 90, 11.51, 10, 10, 0)]
    [InlineData(100, 11.50, 110, 12.65, 5, 0, 0)]
    [InlineData(100, 11.50, 99.99, 0, 0.01, 0.01, 0.01)]
    public void Old_credit_notes_that_were_out_are_not_made_worse(decimal total, decimal tax, decimal before, decimal taxBefore, decimal refund, decimal wantTotal, decimal wantTax) =>
        Assert.Equal(new CreditAmounts(wantTotal, wantTax), Billing.CreditNote(total, tax, before, taxBefore, refund));
}
