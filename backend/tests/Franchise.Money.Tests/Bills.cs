namespace Franchise.Money.Tests;

/// <summary>Random but believable money. Amounts are made in paisa, so the tests can check the server's rupees against whole numbers.</summary>
static class Bills
{
    public const int Cases = 10_000;

    public static readonly Gen<CountryRules> Country = Gen.OneOfConst(Countries.Nepal, Countries.India);

    /// <summary>Small odd amounts as often as large ones, because that's where rounding goes wrong.</summary>
    public static readonly Gen<long> Paisa = Gen.OneOf(Gen.Long[1, 200], Gen.Long[1, 200_000], Gen.Long[1, 100_000_000]);

    public static decimal Rupees(this long paisa) => paisa / 100m;

    /// <summary>True when the amount has no fraction of a paisa.</summary>
    public static bool Whole(this decimal rupees) => decimal.Truncate(rupees * 100) == rupees * 100;

    /// <summary>n / d to the nearest whole number, halves up, in whole numbers only.</summary>
    public static long Nearest(long n, long d) => (2 * n + d) / (2 * d);
}
