namespace Franchise.Api.Hosting;

/// <summary>
/// What a restaurant can have besides the outlet core (orders, tables, bookings, kitchen, menu, till, day close, refunds, customer list, khata,
/// daily checklists, sales reports, staff list and sign-ins). See docs/PACKAGES.md.
/// </summary>
[Flags]
public enum Part
{
    None = 0,
    /// <summary>Stock counts, waste, recipe costs, profit for each dish, buying from suppliers.</summary>
    Stock = 1,
    /// <summary>Orders from the website and the customer app, own delivery and riders, catering.</summary>
    Online = 2,
    /// <summary>Rota, clocking in, payroll, training, food safety and equipment.</summary>
    Staff = 4,
    /// <summary>Expenses, journals, profit and loss, balance sheet.</summary>
    Accounts = 8,
    /// <summary>Offers, points, wallet, gift cards, complaints, ratings and campaigns.</summary>
    Regulars = 16,
    /// <summary>Rooms, stays and the guest register.</summary>
    Hotel = 32,
    /// <summary>For a group that runs franchises: central kitchen, Ready to Cook, royalties and selling franchises.</summary>
    Franchise = 64,
    All = Stock | Online | Staff | Accounts | Regulars | Hotel | Franchise,
}

/// <summary>Marks an endpoint that only works for restaurants with this part.</summary>
public sealed record PartTag(Part Part);

/// <summary>
/// Which parts a restaurant has. The server refuses the rest, and the apps hide them (<c>off</c> in the list of outlets). Nothing is deleted:
/// switching a part back on shows its records again.
/// </summary>
public static class Parts
{
    public static readonly Part[] Each = [Part.Stock, Part.Online, Part.Staff, Part.Accounts, Part.Regulars, Part.Hotel, Part.Franchise];

    /// <summary>"all" (or nothing), "none", or names with commas between them. A typo throws, because it would quietly take something away.</summary>
    public static Part Read(string? list)
    {
        list = list?.Trim() ?? "";
        if (list == "" || list.Equals("all", StringComparison.OrdinalIgnoreCase)) return Part.All;
        if (list.Equals("none", StringComparison.OrdinalIgnoreCase)) return Part.None;
        return list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Aggregate(Part.None, (sum, name) =>
            sum | (Each.Where(p => p.ToString().Equals(name, StringComparison.OrdinalIgnoreCase)).Select(p => (Part?)p).FirstOrDefault()
                ?? throw new FormatException($"There's no part called \"{name}\". Use all, none, or some of {string.Join(", ", Each)}, with commas between them.")));
    }

    public static string Write(Part has) => has == Part.All ? "all" : has == Part.None ? "none" : string.Join(",", Each.Where(p => has.HasFlag(p)));

    /// <summary>Whether the restaurant this work is for has the part.</summary>
    public static bool Has(Part part) => CurrentRestaurant.Value is not { } r || r.Has.HasFlag(part);

    /// <summary>For the apps: what to hide.</summary>
    public static IReadOnlyList<string> Off => [.. Each.Where(p => !Has(p)).Select(p => p.ToString())];

    static string Title(Part p) => p switch
    {
        Part.Stock => "Stock and recipes", Part.Online => "Online orders and delivery", Part.Regulars => "Regular customers", Part.Franchise => "The franchise tools",
        _ => p.ToString(),
    };
    public static string Missing(Part p) => $"{Title(p)} isn't part of this restaurant's package.";

    /// <summary>Everything mapped on what this returns belongs to the part.</summary>
    public static IEndpointRouteBuilder In(this IEndpointRouteBuilder app, Part part) => app.MapGroup("").For(part);
    public static T For<T>(this T endpoint, Part part) where T : IEndpointConventionBuilder => endpoint.WithMetadata(new PartTag(part));

    /// <summary>Refuses what the restaurant doesn't have. After sign-in, so a stranger learns nothing new.</summary>
    public static Task Middleware(HttpContext http, RequestDelegate next) =>
        http.GetEndpoint()?.Metadata.GetMetadata<PartTag>() is { } tag && !Has(tag.Part)
            ? Results.Problem(Missing(tag.Part), statusCode: StatusCodes.Status403Forbidden, extensions: new Dictionary<string, object?> { ["need"] = "part" }).ExecuteAsync(http)
            : next(http);
}
