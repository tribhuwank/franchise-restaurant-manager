using static Franchise.Money.Tests.Bills;

namespace Franchise.Money.Tests;

/// <summary>What gets printed on a tax invoice: the amount in words, the tax year, the number and the tax ID.</summary>
public class InvoiceTests
{
    static readonly Dictionary<string, long> Small = new[]
    {
        "Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve", "Thirteen",
        "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen",
    }.Select((w, i) => (w, n: (long)i))
        .Concat(new[] { "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety" }.Select((w, i) => (w, n: (i + 2) * 10L)))
        .ToDictionary(x => x.w, x => x.n);

    /// <summary>Reads words back into a number, the way a person would.</summary>
    static long Read(string words)
    {
        if (words == "Zero") return 0;
        Assert.DoesNotContain("Zero", words); // "Twenty Zero"
        long total = 0, part = 0;
        foreach (var w in words.Split(' '))
            switch (w)
            {
                case "Hundred": part *= 100; break;
                case "Thousand": total += part * 1000; part = 0; break;
                case "Lakh": total += part * 1_00_000; part = 0; break;
                case "Crore": total = (total + part) * 1_00_00_000; part = 0; break;
                default: part += Small[w]; break;
            }
        return total + part;
    }

    /// <summary>Amounts of every size, with plenty that sit exactly on a hundred, thousand, lakh or crore.</summary>
    static readonly Gen<long> Rupees = Gen.OneOf(
        Gen.Long[0, 2_000], Gen.Long[0, 200_00_00_000],
        Gen.Select(Gen.Long[1, 99], Gen.OneOfConst(100L, 1_000, 1_00_000, 1_00_00_000), (n, size) => n * size));

    [Fact]
    public void The_amount_in_words_says_the_same_as_the_figures() =>
        Gen.Select(Rupees, Gen.OneOf(Gen.Const(0L), Gen.Long[1, 99]), Gen.Bool).Sample((rupees, paisa, nepal) =>
        {
            var words = Invoicing.InWords(rupees + paisa / 100m, nepal ? "NPR" : "INR");
            var (unit, small) = nepal ? ("Nepalese Rupees ", " Paisa") : ("Rupees ", " Paise");
            Assert.StartsWith(unit, words);
            Assert.EndsWith(" Only", words);
            var parts = words[unit.Length..^" Only".Length].Split(" and ");
            Assert.Equal(rupees, Read(parts[0]));
            Assert.Equal(paisa > 0 ? 2 : 1, parts.Length);
            if (paisa == 0) return;
            Assert.EndsWith(small, parts[1]);
            Assert.Equal(paisa, Read(parts[1][..^small.Length]));
        }, iter: Cases);

    [Theory]
    [InlineData(0, "Zero")]
    [InlineData(100, "One Hundred")]
    [InlineData(999, "Nine Hundred Ninety Nine")]
    [InlineData(1_000, "One Thousand")]
    [InlineData(1_00_000, "One Lakh")]
    [InlineData(1_00_00_000, "One Crore")]
    public void The_words_change_at_each_size(long rupees, string words) =>
        Assert.Equal($"Rupees {words} Only", Invoicing.InWords(rupees, "INR"));

    [Theory]
    [InlineData(2027, 3, 31, "2026-27", "2627")]
    [InlineData(2027, 4, 1, "2027-28", "2728")]
    [InlineData(2027, 5, 1, "2027-28", "2728")]
    [InlineData(2099, 12, 31, "2099-00", "9900")]
    public void Indias_tax_year_starts_on_1_April(int y, int m, int d, string label, string code) =>
        Assert.Equal((label, code), Year(Countries.India, y, m, d));

    [Theory]
    [InlineData(2026, 7, 16, "2082/83", "2082-83")]
    [InlineData(2026, 7, 17, "2083/84", "2083-84")]
    [InlineData(2026, 12, 22, "2083/84", "2083-84")]
    [InlineData(2027, 1, 1, "2083/84", "2083-84")]
    public void Nepals_tax_year_starts_on_1_Shrawan(int y, int m, int d, string label, string code) =>
        Assert.Equal((label, code), Year(Countries.Nepal, y, m, d));

    static (string, string) Year(CountryRules country, int y, int m, int d)
    {
        var fy = Invoicing.FiscalYearOf(country, new DateOnly(y, m, d));
        return (fy.Label, fy.Code);
    }

    [Fact]
    public void A_date_or_country_without_rules_is_an_error_not_a_guess()
    {
        var late = Assert.Throws<InvalidOperationException>(() => Year(Countries.Nepal, 2040, 8, 1));
        Assert.Contains("2040-08-01", late.Message);
        var where = Assert.Throws<ArgumentException>(() => Year(Countries.India with { Code = "XX" }, 2026, 1, 1));
        Assert.Contains("XX", where.Message);
        Assert.Contains("XX", Assert.Throws<ArgumentException>(() => Countries.Get("XX")).Message);
    }

    [Fact]
    public void Invoice_numbers_show_the_outlet_the_year_and_six_figures()
    {
        Assert.Equal("3/2627/000042", Invoicing.Number(3, Invoicing.FiscalYearOf(Countries.India, new DateOnly(2026, 12, 11)), 42));
        Assert.Equal("1/2083-84/000042", Invoicing.Number(1, Invoicing.FiscalYearOf(Countries.Nepal, new DateOnly(2026, 12, 11)), 42));
    }

    [Theory]
    [InlineData("IN", "29ABCDE1234F1Z5", true)]
    [InlineData("IN", "600000001", false)]
    [InlineData("NP", "600000001", true)]
    [InlineData("NP", "60000000", false)]
    [InlineData("NP", "29ABCDE1234F1Z5", false)]
    public void Each_country_has_its_own_tax_ID(string country, string id, bool ok) =>
        Assert.Equal(ok, Invoicing.IsValidTaxId(Countries.Get(country), id));

    [Theory]
    [InlineData(0, "0.00")]
    [InlineData(1234567.5, "1,234,567.50")]
    public void Money_shows_two_decimals(double amount, string text) => Assert.Equal(text, Invoicing.Money((decimal)amount));

    /// <summary>These are saved with every order and shown on every bill, so a change here has to be meant.</summary>
    [Fact]
    public void The_countries_are_set_up_as_agreed()
    {
        var (np, india) = (Countries.Get("NP"), Countries.Get("IN"));
        Assert.Equal(("NP", "Nepal", "NPR", "VAT", 0.13m, TaxMode.Inclusive, "Asia/Kathmandu", "PAN"),
            (np.Code, np.Name, np.Currency, np.TaxName, np.TaxRate, np.TaxMode, np.TimeZone, np.TaxRegistrationLabel));
        Assert.Equal(["Cash", "eSewa", "Khalti", "Fonepay", "Card"], np.PaymentMethods);
        Assert.Equal(("IN", "India", "INR", "GST", 0.05m, TaxMode.Exclusive, "Asia/Kolkata", "GSTIN"),
            (india.Code, india.Name, india.Currency, india.TaxName, india.TaxRate, india.TaxMode, india.TimeZone, india.TaxRegistrationLabel));
        Assert.Equal(["Cash", "UPI", "Card"], india.PaymentMethods);
        Assert.Equal(160m, 100m / np.RateToInr);
        Assert.Equal(1m, india.RateToInr);
    }
}
