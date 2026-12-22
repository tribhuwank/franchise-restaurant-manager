using Franchise.Api.Domain;

namespace Franchise.Api.Modules.Growth;

/// <summary>A country's loyalty scheme, from the Settings page.</summary>
public sealed record LoyaltyRules(decimal EarnPer, decimal PointValue, int MinRedeem)
{
    public int PointsFor(decimal paid) => paid <= 0 ? 0 : (int)Math.Floor(paid / EarnPer);

    /// <summary>The most points that can be used on a bill of this much.</summary>
    public int MostFor(decimal bill) => (int)Math.Floor(bill / PointValue);

    /// <summary>What a number of points takes off a bill, in whole paisa: a point can be worth a fraction of one.</summary>
    public decimal Worth(int points) => Math.Round(points * PointValue, 2, MidpointRounding.AwayFromZero);
}

public static partial class Loyalty
{
    /// <summary>The amount an offer takes off a menu total, or why it can't be used.</summary>
    public static (decimal Amount, string? Error) Apply(Discount d, decimal menuSum)
    {
        if (menuSum < d.MinSpend) return (0, $"{d.Name} needs a bill of at least {Invoicing.Money(d.MinSpend)}.");
        var off = d.Kind == DiscountKind.Percent ? Math.Round(menuSum * d.Value / 100, 2, MidpointRounding.AwayFromZero) : d.Value;
        if (d.Kind == DiscountKind.Percent && d.MaxAmount > 0) off = Math.Min(off, d.MaxAmount);
        return (Math.Min(off, menuSum), null);
    }
}
