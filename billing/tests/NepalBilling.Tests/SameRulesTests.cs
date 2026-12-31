using CsCheck;
using Franchise.Api.Domain;
using NepalBilling.Rules;

namespace NepalBilling.Tests;

/// <summary>This program and the restaurant app each have their own copy of the VAT rules. The app's are proved (backend/proofs); these must give the same.</summary>
public class SameRulesTests
{
    static readonly Gen<decimal> Rupees = Gen.Long[1, 5_000_000_00].Select(v => v / 100m);

    [Fact]
    public void Vat_credit_notes_and_what_is_left_come_to_the_same() =>
        Gen.Select(Rupees, Gen.Double[0, 1.2].Array[1, 5]).Sample((total, parts) =>
        {
            var (theirs, mine) = (Billing.Calculate(Countries.Nepal, total), Vat.Of(total));
            Assert.Equal((theirs.Total, theirs.Tax), (mine.Total, mine.Vat));
            Money before = default;
            foreach (var p in parts)
            {
                var refund = Math.Max(0.01m, Math.Round(total * (decimal)p, 2));
                var (a, b) = (Billing.CreditNote(total, theirs.Tax, before.Total, before.Vat, refund), Vat.Credit(mine, before, refund));
                Assert.Equal((a.Total, a.Tax), (b.Total, b.Vat));
                before = new(before.Total + b.Total, before.Vat + b.Vat);
                var (c, d) = (Billing.Remaining(total, theirs.Tax, before.Total, before.Vat), Vat.Remaining(mine, before));
                Assert.Equal((c.Total, c.Tax), (d.Total, d.Vat));
                Assert.Equal(mine, new Money(before.Total + d.Total, before.Vat + d.Vat));
            }
        }, iter: 20_000);

    [Fact]
    public void Lines_before_vat_come_to_the_same() =>
        Rupees.Array[1, 12].Sample(lines =>
        {
            var taxable = Vat.Of(lines.Sum()).Taxable;
            var mine = Vat.TaxableLines(lines, taxable);
            Assert.Equal(Invoicing.TaxableLines(lines, 0.13m, taxable), mine);
            Assert.Equal(taxable, mine.Sum());
        });

    [Fact]
    public void Every_day_has_the_same_miti_and_fiscal_year()
    {
        for (var day = new DateOnly(2023, 1, 1); day.Year < 2032; day = day.AddDays(1))
        {
            var (a, b) = (Franchise.Api.Domain.BikramSambat.TryFrom(day), NepalBilling.Rules.BikramSambat.TryFrom(day));
            Assert.Equal(a?.ToString(), b?.ToString());
            if (a is null) { Assert.Null(NepalBilling.Rules.FiscalYear.Of(day)); continue; }
            var (x, y) = (Invoicing.FiscalYearOf(Countries.Nepal, day), NepalBilling.Rules.FiscalYear.Of(day)!);
            Assert.Equal((x.Label, x.Code), (y.Label, y.Code));
        }
    }

    [Fact]
    public void Amounts_in_words_are_the_same() => Rupees.Sample(v => Assert.Equal(Invoicing.InWords(v, "NPR"), Nepal.InWords(v)));
}
