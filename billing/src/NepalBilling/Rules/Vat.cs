using System.Globalization;
using System.Text;

namespace NepalBilling.Rules;

/// <summary>An amount including VAT, and how much of it is VAT.</summary>
public readonly record struct Money(decimal Total, decimal Vat)
{
    public decimal Taxable => Total - Vat;
}

/// <summary>
/// Nepal's VAT arithmetic. Prices include 13% VAT. These are the same rules the restaurant app uses, which are proved in backend/proofs;
/// SameRulesTests compares the two on random bills.
/// </summary>
public static class Vat
{
    public const decimal Rate = 0.13m;
    /// <summary>An abbreviated tax invoice (no buyer details) is only for sales below this, VAT included.</summary>
    public const decimal AbbreviatedLimit = 10_000m;

    public static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    public static Money Of(decimal total) => new(total, total - Round(total / (1 + Rate)));

    /// <summary>What a refund takes back off a bill after its earlier credit notes. Works from the running total, so pieces add up to exactly the VAT charged.</summary>
    public static Money Credit(Money bill, Money before, decimal refund)
    {
        var total = Math.Clamp(bill.Total - before.Total, 0, refund);
        if (total == 0) return default;
        var vatSoFar = Round((before.Total + total) * bill.Vat / bill.Total);
        return new(total, Math.Clamp(vatSoFar - before.Vat, 0, total));
    }

    /// <summary>What is left of a bill after its credit notes.</summary>
    public static Money Remaining(Money bill, Money credited)
    {
        var total = Math.Max(bill.Total - credited.Total, 0);
        return new(total, Math.Clamp(bill.Vat - credited.Vat, 0, total));
    }

    /// <summary>Splits VAT-inclusive line amounts into values before VAT that add up exactly to <paramref name="taxable"/>.</summary>
    public static IReadOnlyList<decimal> TaxableLines(IReadOnlyList<decimal> amounts, decimal taxable)
    {
        var result = amounts.Select(a => Round(a / (1 + Rate))).ToList();
        var difference = taxable - result.Sum();
        for (var i = result.Count - 1; i >= 0 && difference != 0; i--)
        {
            var change = Math.Max(difference, -result[i]);
            result[i] += change;
            difference -= change;
        }
        return result;
    }
}

/// <summary>A Nepali fiscal year, Shrawan to Ashadh. <paramref name="Label"/> is "2083/84"; <paramref name="Code"/> is how it appears in bill numbers.</summary>
public sealed record FiscalYear(string Label, string Code)
{
    /// <summary>Null when the day is outside the Nepali calendar this program knows: better no bill than one in the wrong year.</summary>
    public static FiscalYear? Of(DateOnly day)
    {
        if (BikramSambat.TryFrom(day) is not { } bs) return null;
        var y = bs.Month >= 4 ? bs.Year : bs.Year - 1;
        return new($"{y}/{(y + 1) % 100:D2}", $"{y}-{(y + 1) % 100:D2}");
    }

    /// <summary>"2083/84" as the tax department writes it: "2083.084".</summary>
    public static string ForCbms(string label) => $"{label[..4]}.0{label[^2..]}";
}

public static class Nepal
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu");
    public static DateTimeOffset Local(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, Zone);
    public static DateOnly Day(DateTimeOffset at) => DateOnly.FromDateTime(Local(at).DateTime);
    /// <summary>The moment a day starts in Nepal, in UTC.</summary>
    public static DateTimeOffset Start(DateOnly day) => new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), Zone.GetUtcOffset(day.ToDateTime(TimeOnly.MinValue))).ToUniversalTime();
    public static BsDate? Miti(DateTimeOffset at) => BikramSambat.TryFrom(Day(at));

    public static bool IsPan(string? s) => s is { Length: 9 } && s.All(char.IsAsciiDigit);
    public static string Money(decimal v) => v.ToString("#,##0.00", CultureInfo.InvariantCulture);

    /// <summary>An amount in words with lakh and crore.</summary>
    public static string InWords(decimal amount)
    {
        amount = Vat.Round(amount);
        var whole = (long)Math.Floor(amount);
        var paisa = (int)((amount - whole) * 100);
        var sb = new StringBuilder($"Nepalese Rupees {Words(whole)}");
        if (paisa > 0) sb.Append($" and {Words(paisa)} Paisa");
        return sb.Append(" Only").ToString();
    }

    static readonly string[] Ones = ["Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten",
        "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen"];
    static readonly string[] Tens = ["", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety"];

    static string Words(long n) => n switch
    {
        < 20 => Ones[n],
        < 100 => Tens[n / 10] + (n % 10 > 0 ? " " + Ones[n % 10] : ""),
        < 1000 => Ones[n / 100] + " Hundred" + Rest(n % 100),
        < 1_00_000 => Words(n / 1000) + " Thousand" + Rest(n % 1000),
        < 1_00_00_000 => Words(n / 1_00_000) + " Lakh" + Rest(n % 1_00_000),
        _ => Words(n / 1_00_00_000) + " Crore" + Rest(n % 1_00_00_000),
    };
    static string Rest(long n) => n > 0 ? " " + Words(n) : "";
}
