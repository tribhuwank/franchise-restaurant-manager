namespace Franchise.Api.Domain;

public enum TaxMode
{
    /// <summary>Tax is added on top of menu prices (India GST).</summary>
    Exclusive,
    /// <summary>Menu prices already include tax (Nepal VAT).</summary>
    Inclusive
}

public sealed record CountryRules(
    string Code,
    string Name,
    string Currency,
    TaxMode TaxMode,
    decimal TaxRate,
    string TaxName,
    decimal RateToInr,
    IReadOnlyList<string> PaymentMethods,
    string TimeZone,
    string TaxRegistrationLabel);

public static class Countries
{
    // Nepal: menu prices must include 13% VAT and restaurants may not add a service charge
    // (Supreme Court ruling, January 2023). NPR is pegged at 1.6 NPR = 1 INR.
    public static readonly CountryRules Nepal = new("NP", "Nepal", "NPR", TaxMode.Inclusive, 0.13m, "VAT", 1m / 1.6m,
        ["Cash", "eSewa", "Khalti", "Fonepay", "Card"], "Asia/Kathmandu", "PAN");

    // India: restaurant service is charged 5% GST on top of the menu price.
    public static readonly CountryRules India = new("IN", "India", "INR", TaxMode.Exclusive, 0.05m, "GST", 1m,
        ["Cash", "UPI", "Card"], "Asia/Kolkata", "GSTIN");

    public static readonly IReadOnlyDictionary<string, CountryRules> All =
        new Dictionary<string, CountryRules> { ["NP"] = Nepal, ["IN"] = India };

    public static CountryRules Get(string code) =>
        All.TryGetValue(code, out var c) ? c : throw new ArgumentException($"Unsupported country '{code}'.", nameof(code));
}

public sealed record BillTotals(decimal Subtotal, decimal Tax, decimal Total);

/// <summary>What one refund takes back off an invoice: how much of the invoice, and how much of that is tax.</summary>
public sealed record CreditAmounts(decimal Total, decimal Tax);

public static class Billing
{
    /// <summary>Works out subtotal, tax and total from the sum of menu prices on a bill.</summary>
    public static BillTotals Calculate(CountryRules country, decimal menuPriceSum)
    {
        if (menuPriceSum < 0) throw new ArgumentOutOfRangeException(nameof(menuPriceSum));
        if (country.TaxMode == TaxMode.Exclusive)
        {
            var tax = Math.Round(menuPriceSum * country.TaxRate, 2, MidpointRounding.AwayFromZero);
            return new BillTotals(menuPriceSum, tax, menuPriceSum + tax);
        }
        var net = Math.Round(menuPriceSum / (1 + country.TaxRate), 2, MidpointRounding.AwayFromZero);
        return new BillTotals(net, menuPriceSum - net, menuPriceSum);
    }

    /// <summary>
    /// What a refund takes back off an invoice, after the credit notes already given for it. Works from the running total, so refunding a bill in pieces
    /// takes back exactly the tax that was charged: rounding each piece by itself would leave a paisa too much or too little.
    /// A tip isn't on the invoice, so money given back past the invoice total takes nothing more off it.
    /// </summary>
    public static CreditAmounts CreditNote(decimal invoiceTotal, decimal invoiceTax, decimal creditedBefore, decimal taxBefore, decimal refund)
    {
        var total = Math.Clamp(invoiceTotal - creditedBefore, 0, refund);
        if (total == 0) return new CreditAmounts(0, 0);
        var taxSoFar = Math.Round((creditedBefore + total) * invoiceTax / invoiceTotal, 2, MidpointRounding.AwayFromZero);
        return new CreditAmounts(total, Math.Clamp(taxSoFar - taxBefore, 0, total));
    }

    /// <summary>
    /// What is left of an invoice after its credit notes. Cancelling the invoice takes back this much, since the credit notes took the rest,
    /// and a new invoice for the same sale is for this much.
    /// </summary>
    public static CreditAmounts Remaining(decimal invoiceTotal, decimal invoiceTax, decimal credited, decimal taxCredited)
    {
        var total = Math.Max(invoiceTotal - credited, 0);
        return new CreditAmounts(total, Math.Clamp(invoiceTax - taxCredited, 0, total));
    }

    /// <summary>Converts an amount in a country's currency to the head office reporting currency (INR).</summary>
    public static decimal ToInr(CountryRules country, decimal amount) =>
        Math.Round(amount * country.RateToInr, 2, MidpointRounding.AwayFromZero);
}
