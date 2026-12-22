namespace Franchise.Api.Domain;

/// <summary>The brand of the restaurant being served, printed at the top of receipts and invoices and used in texts.</summary>
public static class Brand
{
    /// <summary>The business this server was set up for.</summary>
    public const string MainName = "Nepali Grains";
    public static string Name => Hosting.CurrentRestaurant.Value?.Name ?? MainName;
}
