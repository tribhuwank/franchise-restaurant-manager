using System.Linq.Expressions;
using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.MenuSupply;

public record CountStock(decimal? Quantity, string? Reason, string? Note);
/// <param name="Difference">New less old: below zero is missing, above zero is found.</param>
/// <param name="Cost">The difference at cost, with the same sign.</param>
public record StockCountDto(int Id, int IngredientId, string Ingredient, string Unit, decimal OldQuantity, decimal NewQuantity, decimal Difference, string Reason, string? Note,
    decimal? UnitCost, decimal? Cost, string Currency, string CountedBy, DateTimeOffset At, bool Undone);
/// <param name="Unpriced">Differences left out of the money because no supplier lists a price.</param>
public record StockCountList(DateOnly From, DateOnly To, string Currency, decimal Missing, decimal Found, int Unpriced, IReadOnlyList<StockCountDto> Entries);

public record StockCountOutletRow(int OutletId, string Outlet, string Currency, int Counts, decimal Missing, decimal Found, decimal MissingInr, decimal FoundInr, int Unpriced);
public record StockCountItemRow(int IngredientId, string Ingredient, string Unit, decimal Quantity, decimal CostInr);
public record StockCountReport(DateOnly From, DateOnly To, decimal MissingInr, decimal FoundInr, IReadOnlyList<StockCountOutletRow> Outlets, IReadOnlyList<StockCountItemRow> Items);

/// <summary>
/// A manager corrects stock to what was counted, with a reason. The app expected the old count from sales, waste and deliveries, so the gap is stock
/// nobody can account for. It is reported as missing or found, at cost, and never touches sales.
/// </summary>
public static class StockCounts
{
    /// <summary>Counts that are a difference to look into: not undone, and not stock that was simply never entered.</summary>
    public static readonly Expression<Func<StockCount, bool>> IsDifference =
        c => c.UndoneAt == null && c.Reason != CountReason.Opening && c.Reason != CountReason.Delivery;
    static readonly Func<StockCount, bool> Differs = IsDifference.Compile();

    static decimal? Cost(StockCount c) => c.UnitCost is decimal u ? Suppliers.Money(u * (c.NewQuantity - c.OldQuantity)) : null;

    static StockCountDto ToDto(StockCount c) => new(c.Id, c.IngredientId, c.Ingredient!.Name, c.Ingredient.Unit, c.OldQuantity, c.NewQuantity, c.NewQuantity - c.OldQuantity,
        c.Reason.ToString(), c.Note, c.UnitCost, Cost(c), c.Currency, c.CountedBy, c.At, c.UndoneAt is not null);

    static (decimal Missing, decimal Found, int Unpriced) Totals(IEnumerable<StockCount> counts)
    {
        var real = counts.Where(c => Differs(c) && c.NewQuantity != c.OldQuantity).ToList();
        return (real.Sum(c => Math.Max(0, -(Cost(c) ?? 0))), real.Sum(c => Math.Max(0, Cost(c) ?? 0)), real.Count(c => c.UnitCost is null));
    }

    static IResult Invalid(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = [message] });

    /// <summary>Orders take stock off under this lock (<see cref="Selling.Orders.NextNumberAsync"/>), so a sale can't slip in between reading and correcting. Anything that changes stock takes it first.</summary>
    public static Task LockAsync(AppDb db, int outletId) => db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({outletId})");

    /// <summary>Puts a dish's ingredients back into an outlet's stock. Call it in a transaction.</summary>
    public static async Task PutBackAsync(AppDb db, int outletId, IEnumerable<(int MenuItemId, int Quantity)> dishes, CancellationToken ct = default)
    {
        var list = dishes.ToList();
        var ids = list.Select(l => l.MenuItemId).ToList();
        var recipes = await db.RecipeLines.Where(r => ids.Contains(r.MenuItemId)).ToListAsync(ct);
        await LockAsync(db, outletId);
        foreach (var back in list.SelectMany(l => recipes.Where(r => r.MenuItemId == l.MenuItemId).Select(r => (r.IngredientId, Quantity: r.Quantity * l.Quantity))).GroupBy(x => x.IngredientId))
        {
            var quantity = back.Sum(x => x.Quantity);
            await db.StockLevels.Where(s => s.OutletId == outletId && s.IngredientId == back.Key).ExecuteUpdateAsync(u => u.SetProperty(s => s.Quantity, s => s.Quantity + quantity), ct);
        }
    }

    static async Task<List<StockCount>> EntriesAsync(AppDb db, Outlet o, DateOnly from, DateOnly to)
    {
        var c = Countries.Get(o.CountryCode);
        var (start, end) = Suppliers.Window(from, to);
        var rows = await db.StockCounts.Include(x => x.Ingredient).Where(x => x.OutletId == o.Id && x.At >= start && x.At < end).OrderByDescending(x => x.At).ToListAsync();
        return rows.Where(x => Suppliers.LocalDate(c, x.At) is var d && d >= from && d <= to).ToList();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var m = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Inventory").ForOutlet(Roles.Manager);

        m.MapPost("/stock/{ingredientId:int}/count", async (int outletId, int ingredientId, CountStock req, AppDb db, ClaimsPrincipal user, TimeProvider clock, HttpContext http) =>
        {
            if (req.Quantity is not decimal counted || counted is < 0 or > 100_000) return Invalid("Enter how much you counted, 0 or more.");
            counted = Math.Round(counted, 3);
            if (!Enum.GetNames<CountReason>().Contains(req.Reason)) return Invalid("Pick a reason.");
            var reason = Enum.Parse<CountReason>(req.Reason!);
            var note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim();
            if (note?.Length > 200) return Invalid("Keep the note under 200 characters.");
            if (reason == CountReason.Other && note is null) return Invalid("Say what happened when the reason is Other.");
            var o = await db.Outlets.FindAsync(outletId);

            await using var tx = await db.Database.BeginTransactionAsync();
            await LockAsync(db, outletId);
            var stock = await db.StockLevels.Include(s => s.Ingredient).SingleOrDefaultAsync(s => s.OutletId == outletId && s.IngredientId == ingredientId);
            if (o is null || stock is null) return Results.NotFound();
            if (reason is CountReason.Opening or CountReason.Delivery && counted < stock.Quantity)
                return Invalid($"That is less than the {stock.Quantity:0.###} {stock.Ingredient!.Unit} the app expects, so it needs another reason, such as Regular count or Missing.");
            if (reason == CountReason.Opening && await db.StockCounts.AnyAsync(x => x.OutletId == outletId && x.IngredientId == ingredientId && x.UndoneAt == null))
                return Invalid($"{stock.Ingredient!.Name} has been counted before. Pick another reason.");

            var entry = new StockCount
            {
                OutletId = outletId, IngredientId = ingredientId, Ingredient = stock.Ingredient, OldQuantity = stock.Quantity, NewQuantity = counted, Reason = reason, Note = note,
                UnitCost = await Suppliers.UnitCostAsync(db, o.CountryCode, ingredientId), Currency = Countries.Get(o.CountryCode).Currency,
                UserId = user.UserId(), CountedBy = user.FindFirstValue("display_name") ?? "", At = clock.GetUtcNow(),
            };
            stock.Quantity = counted;
            db.StockCounts.Add(entry);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            http.AuditNote($"{stock.Ingredient!.Name} from {entry.OldQuantity:0.###} to {counted:0.###} {stock.Ingredient.Unit}, {reason}");
            return Results.Created($"/api/outlets/{outletId}/stock-counts/{entry.Id}", ToDto(entry));
        });

        m.MapGet("/stock-counts", async (int outletId, DateOnly? from, DateOnly? to, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            if (Suppliers.Range(from, to, Loyalty.Today(c, clock.GetUtcNow()), 30) is not var (f, t)) return Invalid("Pick a range of up to a year, ending after it starts.");
            var list = await EntriesAsync(db, o, f, t);
            var (missing, found, unpriced) = Totals(list);
            return Results.Ok(new StockCountList(f, t, c.Currency, missing, found, unpriced, list.Select(ToDto).ToList()));
        });

        // A mistyped count: the difference goes back, and sales or deliveries since then stay counted.
        m.MapPost("/stock-counts/{id:int}/undo", async (int outletId, int id, AppDb db, TimeProvider clock, HttpContext http) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            await LockAsync(db, outletId);
            var c = await db.StockCounts.Include(x => x.Ingredient).SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (c is null) return Results.NotFound();
            if (c.UndoneAt is not null) return Results.Conflict("Already taken back.");
            var stock = await db.StockLevels.FindAsync(outletId, c.IngredientId);
            stock!.Quantity = Math.Max(0, stock.Quantity + c.OldQuantity - c.NewQuantity);
            c.UndoneAt = clock.GetUtcNow();
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            http.AuditNote($"{c.Ingredient!.Name}, count of {c.NewQuantity:0.###} {c.Ingredient.Unit} taken back");
            return Results.Ok(ToDto(c));
        });

        // Head office sees every outlet; a manager sees their own.
        app.MapGet("/api/reports/stock-counts", async (DateOnly? from, DateOnly? to, int? outletId, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var today = Countries.All.Values.Max(c => Loyalty.Today(c, clock.GetUtcNow()));
            if (Suppliers.Range(from, to, today, 7) is not var (f, t)) return Invalid("Pick a range of up to a year, ending after it starts.");
            if (!Roles.IsHeadOffice(user.Role()))
            {
                if (user.Role() != Roles.Manager || (outletId is int asked && asked != user.OutletId())) return Results.Forbid();
                outletId = user.OutletId();
            }
            var rows = new List<StockCountOutletRow>();
            var lost = new List<(StockCount C, decimal Inr)>();
            foreach (var o in await db.Outlets.Where(o => outletId == null || o.Id == outletId).OrderBy(o => o.Id).ToListAsync())
            {
                var c = Countries.Get(o.CountryCode);
                var live = (await EntriesAsync(db, o, f, t)).Where(x => x.UndoneAt is null).ToList();
                var (missing, found, unpriced) = Totals(live);
                rows.Add(new StockCountOutletRow(o.Id, o.Name, c.Currency, live.Count, missing, found, Billing.ToInr(c, missing), Billing.ToInr(c, found), unpriced));
                lost.AddRange(live.Where(x => Differs(x) && x.NewQuantity < x.OldQuantity).Select(x => (x, Billing.ToInr(c, -(Cost(x) ?? 0)))));
            }
            var items = lost.GroupBy(x => x.C.IngredientId)
                .Select(g => new StockCountItemRow(g.Key, g.First().C.Ingredient!.Name, g.First().C.Ingredient!.Unit, g.Sum(x => x.C.OldQuantity - x.C.NewQuantity), g.Sum(x => x.Inr)))
                .OrderByDescending(r => r.CostInr).ThenByDescending(r => r.Quantity).Take(10).ToList();
            return Results.Ok(new StockCountReport(f, t, rows.Sum(r => r.MissingInr), rows.Sum(r => r.FoundInr), rows, items));
        }).WithTags("Inventory").RequireAuthorization();
    }
}
