using static Franchise.Money.Tests.Bills;

namespace Franchise.Money.Tests;

public class BillTests
{
    [Fact]
    public void Net_and_tax_add_up_to_the_total_to_the_paisa() =>
        Gen.Select(Country, Paisa).Sample((c, p) =>
        {
            var b = Billing.Calculate(c, p.Rupees());
            Assert.Equal(b.Total, b.Subtotal + b.Tax);
            Assert.True(b.Subtotal >= 0 && b.Tax >= 0);
            Assert.True(b.Subtotal.Whole() && b.Tax.Whole() && b.Total.Whole());
        }, iter: Cases);

    [Fact]
    public void Nepal_customers_pay_the_menu_price_and_vat_is_13_parts_in_113() =>
        Paisa.Sample(p =>
        {
            var b = Billing.Calculate(Countries.Nepal, p.Rupees());
            Assert.Equal(p.Rupees(), b.Total);
            Assert.Equal(Nearest(p * 100, 113).Rupees(), b.Subtotal);
        }, iter: Cases);

    [Fact]
    public void India_adds_5_percent_to_the_nearest_paisa() =>
        Paisa.Sample(p =>
        {
            var b = Billing.Calculate(Countries.India, p.Rupees());
            Assert.Equal(p.Rupees(), b.Subtotal);
            Assert.Equal(Nearest(p * 5, 100).Rupees(), b.Tax);
        }, iter: Cases);

    [Fact]
    public void A_bigger_bill_never_costs_less_or_carries_less_tax() =>
        Gen.Select(Country, Paisa, Paisa).Sample((c, p, more) =>
        {
            var (small, big) = (Billing.Calculate(c, p.Rupees()), Billing.Calculate(c, (p + more).Rupees()));
            Assert.True(big.Total > small.Total && big.Tax >= small.Tax && big.Subtotal >= small.Subtotal);
        }, iter: Cases);

    [Fact]
    public void Nothing_sold_is_nothing_owed_and_a_negative_bill_is_refused()
    {
        foreach (var c in Countries.All.Values)
        {
            Assert.Equal(new BillTotals(0, 0, 0), Billing.Calculate(c, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Billing.Calculate(c, -0.01m));
        }
    }

    [Fact]
    public void Head_office_rupees_are_within_half_a_paisa_of_the_peg() =>
        Paisa.Sample(p =>
        {
            Assert.Equal(Nearest(p * 5, 8).Rupees(), Billing.ToInr(Countries.Nepal, p.Rupees()));
            Assert.Equal(p.Rupees(), Billing.ToInr(Countries.India, p.Rupees()));
        }, iter: Cases);

    static readonly Gen<long[]> LineAmounts = Paisa.Array[1, 30];

    [Fact]
    public void Invoice_lines_before_vat_add_up_to_the_taxable_amount_and_none_is_negative() =>
        LineAmounts.Sample(lines =>
        {
            var taxable = Billing.Calculate(Countries.Nepal, lines.Sum().Rupees()).Subtotal;
            var before = Invoicing.TaxableLines([.. lines.Select(l => l.Rupees())], 0.13m, taxable);
            Assert.Equal(lines.Length, before.Count);
            Assert.Equal(taxable, before.Sum());
            Assert.All(before, b => Assert.True(b >= 0 && b.Whole(), $"{b}"));
            // Rounding goes on the last line, so an ordinary bill shows every other line's own value.
            if (lines[^1] > 100) Assert.All(before.SkipLast(1).Zip(lines), x => Assert.Equal(Nearest(x.Second * 100, 113).Rupees(), x.First));
        }, iter: Cases);

    [Fact]
    public void An_empty_invoice_has_no_lines() => Assert.Empty(Invoicing.TaxableLines([], 0.13m, 0));

    [Fact]
    public void Amounts_in_words_read_back_as_the_same_amount() =>
        Gen.OneOf(Paisa, Gen.Long[0, 99_999_999_999]).Sample(p =>
        {
            Assert.Equal(p, ReadBack(Invoicing.InWords(p.Rupees(), "NPR"), "Nepalese Rupees", "Paisa"));
            Assert.Equal(p, ReadBack(Invoicing.InWords(p.Rupees(), "INR"), "Rupees", "Paise"));
        }, iter: Cases);

    /// <summary>Turns "Rupees One Lakh Two Hundred and Five Paise Only" back into paisa.</summary>
    static long ReadBack(string text, string unit, string small)
    {
        Assert.StartsWith(unit + " ", text);
        Assert.EndsWith(" Only", text);
        var parts = text[(unit.Length + 1)..^5].Split(" and ");
        Assert.InRange(parts.Length, 1, 2);
        if (parts.Length == 2) Assert.EndsWith(" " + small, parts[1]);
        return Number(parts[0]) * 100 + (parts.Length == 2 ? Number(parts[1][..^(small.Length + 1)]) : 0);
    }

    static readonly string[] Units = ["Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve", "Thirteen",
        "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen"];
    static readonly string[] Tens = ["Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety"];

    static long Number(string words)
    {
        long total = 0, part = 0;
        foreach (var w in words.Split(' '))
        {
            if (Array.IndexOf(Units, w) is >= 0 and var u) part += u;
            else if (Array.IndexOf(Tens, w) is >= 0 and var t) part += (t + 2) * 10;
            else if (w == "Hundred") part *= 100;
            else { total = w == "Crore" ? (total + part) * 10_000_000 : total + part * (w == "Lakh" ? 100_000 : w == "Thousand" ? 1000 : throw new FormatException(w)); part = 0; }
        }
        return total + part;
    }
}
