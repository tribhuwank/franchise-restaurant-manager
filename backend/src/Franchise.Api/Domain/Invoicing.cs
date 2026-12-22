using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Franchise.Api.Domain;

public enum InvoiceKind
{
    /// <summary>Full tax invoice: India GST tax invoice, or Nepal VAT tax invoice with buyer details.</summary>
    TaxInvoice,
    /// <summary>Nepal only: abbreviated tax invoice for VAT-inclusive sales up to NPR 10,000 to unregistered buyers.</summary>
    AbbreviatedTaxInvoice
}

public enum InvoiceStatus { Issued, Cancelled }

public sealed record FiscalYear(string Label, string Code);

public static partial class Invoicing
{
    /// <summary>India: SAC for restaurant service (5% GST, no input tax credit).</summary>
    public const string RestaurantSac = "996331";

    /// <summary>Nepal: abbreviated tax invoice limit, VAT inclusive.</summary>
    public const decimal NepalAbbreviatedLimit = 10_000m;

    /// <summary>India: above this an unregistered buyer's name, address and state must be on the invoice.</summary>
    public const decimal IndiaUnregisteredDetailsLimit = 50_000m;

    /// <summary>Nepal fiscal years start on Shrawan 1 (Bikram Sambat), which moves each year in the Gregorian calendar.</summary>
    public static IReadOnlyList<(int BsYear, DateOnly Starts)> NepalFiscalYearStarts => BikramSambat.FiscalYearStarts;

    /// <summary>The fiscal year a sale on this local date belongs to. India runs April to March; Nepal Shrawan to Ashadh.</summary>
    public static FiscalYear FiscalYearOf(CountryRules country, DateOnly localDate)
    {
        if (country.Code == "IN")
        {
            var start = localDate.Month >= 4 ? localDate.Year : localDate.Year - 1;
            return new FiscalYear($"{start}-{(start + 1) % 100:D2}", $"{start % 100:D2}{(start + 1) % 100:D2}");
        }
        if (country.Code == "NP")
        {
            if (BikramSambat.TryFrom(localDate) is not { } day)
                throw new InvalidOperationException($"The Nepali calendar for {localDate:yyyy-MM-dd} is not set up. Add the year to BikramSambat.");
            var bs = day.Month >= 4 ? day.Year : day.Year - 1;
            return new FiscalYear($"{bs}/{(bs + 1) % 100:D2}", $"{bs}-{(bs + 1) % 100:D2}");
        }
        throw new ArgumentException($"No invoice rules for {country.Code}.");
    }

    /// <summary>
    /// Invoice number. India allows at most 16 characters (letters, digits, '-' and '/'), unique in the fiscal year.
    /// Example: India "3/2627/000042", Nepal "1/2083-84/000042".
    /// </summary>
    public static string Number(int outletId, FiscalYear fy, int sequence) => $"{outletId}/{fy.Code}/{sequence:D6}";

    [GeneratedRegex("^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$")]
    private static partial Regex GstinPattern();

    [GeneratedRegex("^[0-9]{9}$")]
    private static partial Regex PanPattern();

    public static bool IsValidTaxId(CountryRules country, string id) =>
        country.Code == "IN" ? GstinPattern().IsMatch(id) : PanPattern().IsMatch(id);

    /// <summary>Amount in words in the Indian and Nepali numbering system (lakh, crore).</summary>
    public static string InWords(decimal amount, string currency)
    {
        amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        var whole = (long)Math.Floor(amount);
        var paise = (int)((amount - whole) * 100);
        var unit = currency == "NPR" ? "Nepalese Rupees" : "Rupees";
        var small = currency == "NPR" ? "Paisa" : "Paise";
        var sb = new StringBuilder($"{unit} {Words(whole)}");
        if (paise > 0) sb.Append($" and {Words(paise)} {small}");
        return sb.Append(" Only").ToString();
    }

    static readonly string[] Ones = ["Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten",
        "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen"];
    static readonly string[] Tens = ["", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety"];

    static string Words(long n)
    {
        if (n < 20) return Ones[n];
        if (n < 100) return Tens[n / 10] + (n % 10 > 0 ? " " + Ones[n % 10] : "");
        if (n < 1000) return Ones[n / 100] + " Hundred" + (n % 100 > 0 ? " " + Words(n % 100) : "");
        if (n < 1_00_000) return Words(n / 1000) + " Thousand" + (n % 1000 > 0 ? " " + Words(n % 1000) : "");
        if (n < 1_00_00_000) return Words(n / 1_00_000) + " Lakh" + (n % 1_00_000 > 0 ? " " + Words(n % 1_00_000) : "");
        return Words(n / 1_00_00_000) + " Crore" + (n % 1_00_00_000 > 0 ? " " + Words(n % 1_00_00_000) : "");
    }

    /// <summary>Splits tax-inclusive line amounts into taxable values that add up exactly to the bill's taxable amount.</summary>
    public static IReadOnlyList<decimal> TaxableLines(IReadOnlyList<decimal> inclusiveAmounts, decimal rate, decimal billTaxable)
    {
        var result = inclusiveAmounts.Select(a => Math.Round(a / (1 + rate), 2, MidpointRounding.AwayFromZero)).ToList();
        // The rounding difference goes on the last line, or further up when that line is too small to take it off.
        var difference = billTaxable - result.Sum();
        for (var i = result.Count - 1; i >= 0 && difference != 0; i--)
        {
            var change = Math.Max(difference, -result[i]);
            result[i] += change;
            difference -= change;
        }
        return result;
    }

    public static string Money(decimal v) => v.ToString("#,##0.00", CultureInfo.InvariantCulture);
}
