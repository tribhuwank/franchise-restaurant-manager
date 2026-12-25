namespace Franchise.Api.Domain;

/// <summary>The allergens staff can mark on dishes and guests, and what kind of food a dish is. India wants every dish marked vegetarian or not.</summary>
public static class Allergens
{
    public static readonly string[] All = ["Gluten", "Dairy", "Egg", "Nuts", "Peanuts", "Soy", "Sesame", "Fish", "Shellfish", "Mustard"];
    public static readonly string[] Diets = ["Vegan", "Vegetarian", "Non-vegetarian"];

    /// <summary>Splits a stored list, keeping only known names in their usual spelling.</summary>
    public static string[] Parse(string? csv) => string.IsNullOrWhiteSpace(csv) ? [] :
        csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => All.FirstOrDefault(a => a.Equals(x, StringComparison.OrdinalIgnoreCase))).OfType<string>().Distinct().ToArray();

    /// <summary>Joins names for storage, or null for none. Unknown names are an error, returned in <paramref name="unknown"/>.</summary>
    public static string? Join(IEnumerable<string>? names, out string[] unknown)
    {
        var list = (names ?? []).Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
        unknown = list.Where(n => !All.Contains(n, StringComparer.OrdinalIgnoreCase)).ToArray();
        var ok = Parse(string.Join(',', list));
        return ok.Length == 0 ? null : string.Join(',', All.Where(ok.Contains));
    }

    public static string? Diet(string? diet) => Diets.FirstOrDefault(d => d.Equals(diet?.Trim(), StringComparison.OrdinalIgnoreCase));
}
