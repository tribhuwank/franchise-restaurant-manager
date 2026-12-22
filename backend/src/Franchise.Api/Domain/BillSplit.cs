namespace Franchise.Api.Domain;

/// <summary>Food on a table that isn't on a bill yet (or a part of it that one bill takes).</summary>
public sealed record SplitItem(int MenuItemId, string Name, decimal UnitPrice, int Quantity);
public sealed record SplitWant(int MenuItemId, int Quantity);

public static class BillSplit
{
    /// <summary>
    /// Hands out what's left on a table to each bill, in the order the bills were asked for. Bills that name items are served first; a bill that names
    /// none (null) takes everything still left. Says what's wrong instead when an item is asked for more often than it was ordered.
    /// </summary>
    public static (IReadOnlyList<IReadOnlyList<SplitItem>>? Bills, string? Error) Divide(IReadOnlyList<SplitItem> remaining, IReadOnlyList<IReadOnlyList<SplitWant>?> asked)
    {
        var left = remaining.Select(r => r.Quantity).ToArray();
        var bills = new IReadOnlyList<SplitItem>[asked.Count];
        foreach (var (wants, at) in asked.Select((a, i) => (a, i)).OrderBy(x => x.a is null))
        {
            var lines = new List<SplitItem>();
            void Take(int i, int quantity)
            {
                left[i] -= quantity;
                lines.Add(remaining[i] with { Quantity = quantity });
            }
            if (wants is null)
            {
                for (var i = 0; i < left.Length; i++) if (left[i] > 0) Take(i, left[i]);
            }
            else
            {
                if (wants.Count == 0 || wants.Any(l => l.Quantity < 1)) return (null, "Each bill needs items with quantities of at least 1.");
                foreach (var want in wants.GroupBy(l => l.MenuItemId).Select(x => (Id: x.Key, Quantity: x.Sum(l => l.Quantity))))
                {
                    var need = want.Quantity;
                    for (var i = 0; i < left.Length && need > 0; i++)
                    {
                        if (remaining[i].MenuItemId != want.Id || left[i] == 0) continue;
                        var take = Math.Min(need, left[i]);
                        Take(i, take);
                        need -= take;
                    }
                    if (need > 0)
                        return (null, $"There aren't {want.Quantity} of {remaining.FirstOrDefault(r => r.MenuItemId == want.Id)?.Name ?? $"item {want.Id}"} left to bill.");
                }
            }
            if (lines.Count == 0) return (null, "A bill would have nothing on it.");
            bills[at] = lines;
        }
        return (bills, null);
    }
}
