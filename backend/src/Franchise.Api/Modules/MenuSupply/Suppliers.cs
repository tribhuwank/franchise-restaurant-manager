using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.MenuSupply;

public record IngredientDto(int Id, string Name, string Unit);
public record SupplierPriceDto(int IngredientId, string Ingredient, string Unit, decimal UnitPrice);
public record SupplierDto(int Id, string Name, string CountryCode, string Currency, string? Contact, string? Phone, string? Email, int LeadDays, bool Active,
    IReadOnlyList<SupplierPriceDto> Prices);
public record SavePrice(int IngredientId, decimal UnitPrice);
public record SaveSupplier(string Name, string CountryCode, string? Contact, string? Phone, string? Email, int LeadDays, bool Active, List<SavePrice>? Prices);

public record LogWaste(int IngredientId, decimal Quantity, WasteReason Reason, string? Note);
public record WasteDto(int Id, int IngredientId, string Ingredient, string Unit, decimal Quantity, string Reason, string? Note, decimal? UnitCost, decimal? Cost,
    string Currency, string LoggedBy, DateTimeOffset At, bool Undone);
public record WasteList(DateOnly From, DateOnly To, string Currency, decimal Cost, int UnpricedEntries, IReadOnlyList<WasteDto> Entries);

public record WasteOutletRow(int OutletId, string Outlet, string Currency, int Entries, decimal Cost, decimal CostInr, int UnpricedEntries);
public record WasteReasonRow(string Reason, int Entries, decimal CostInr);
public record WasteItemRow(int IngredientId, string Ingredient, string Unit, decimal Quantity, decimal CostInr);
public record WasteReport(DateOnly From, DateOnly To, decimal CostInr, IReadOnlyList<WasteOutletRow> Outlets, IReadOnlyList<WasteReasonRow> Reasons,
    IReadOnlyList<WasteItemRow> Items);

/// <summary>Supplier price lists (per country) and the waste log, with what the waste cost.</summary>
public static class Suppliers
{
    static SupplierDto ToDto(Supplier s) => new(s.Id, s.Name, s.CountryCode, Countries.Get(s.CountryCode).Currency, s.Contact, s.Phone, s.Email, s.LeadDays, s.Active,
        s.Prices.OrderBy(p => p.Ingredient?.Name).Select(p => new SupplierPriceDto(p.IngredientId, p.Ingredient?.Name ?? "", p.Ingredient?.Unit ?? "", p.UnitPrice)).ToList());

    static WasteDto ToDto(WasteEntry w) => new(w.Id, w.IngredientId, w.Ingredient?.Name ?? "", w.Ingredient?.Unit ?? "", w.Quantity, w.Reason.ToString(), w.Note,
        w.UnitCost, w.UnitCost is decimal u ? Money(u * w.Quantity) : null, w.Currency, w.LoggedBy, w.At, w.UndoneAt is not null);

    internal static decimal Money(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    static IResult Invalid(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = [message] });

    /// <summary>What one unit of an ingredient costs an outlet in this country: the lowest price any active supplier lists.</summary>
    public static Task<decimal?> UnitCostAsync(AppDb db, string countryCode, int ingredientId) =>
        db.SupplierPrices.Where(p => p.IngredientId == ingredientId && db.Suppliers.Any(s => s.Id == p.SupplierId && s.Active && s.CountryCode == countryCode))
            .MinAsync(p => (decimal?)p.UnitPrice);

    /// <summary>Start and end instants that cover the local dates from..to, for an index-friendly filter before the exact local-date check.</summary>
    internal static (DateTimeOffset Start, DateTimeOffset End) Window(DateOnly from, DateOnly to) =>
        (new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1), new DateTimeOffset(to.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(2));

    internal static DateOnly LocalDate(CountryRules c, DateTimeOffset at) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone)).DateTime);

    static async Task<List<WasteEntry>> EntriesAsync(AppDb db, Outlet o, DateOnly from, DateOnly to)
    {
        var c = Countries.Get(o.CountryCode);
        var (start, end) = Window(from, to);
        var rows = await db.Waste.Include(w => w.Ingredient).Where(w => w.OutletId == o.Id && w.At >= start && w.At < end)
            .OrderByDescending(w => w.At).ToListAsync();
        return rows.Where(w => LocalDate(c, w.At) is var d && d >= from && d <= to).ToList();
    }

    internal static (DateOnly, DateOnly)? Range(DateOnly? from, DateOnly? to, DateOnly today, int defaultDays)
    {
        var (f, t) = (from ?? today.AddDays(-(defaultDays - 1)), to ?? today);
        return t < f || t.DayNumber - f.DayNumber > SalesReport.MaxDays ? null : (f, t);
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        // Head office keeps the supplier list and prices.
        var hq = app.MapGroup("/api").WithTags("Suppliers").RequireAuthorization(Access.HeadOfficePolicy);
        hq.MapGet("/ingredients", async (AppDb db) =>
            (await db.Ingredients.OrderBy(i => i.Name).ToListAsync()).Select(i => new IngredientDto(i.Id, i.Name, i.Unit)));
        hq.MapGet("/suppliers", async (AppDb db) =>
            (await db.Suppliers.Include(s => s.Prices).ThenInclude(p => p.Ingredient).OrderBy(s => s.CountryCode).ThenBy(s => s.Name).ToListAsync()).Select(ToDto));
        hq.MapPost("/suppliers", (SaveSupplier req, AppDb db, TimeProvider clock) => SaveAsync(null, req, db, clock));
        hq.MapPut("/suppliers/{id:int}", (int id, SaveSupplier req, AppDb db, TimeProvider clock) => SaveAsync(id, req, db, clock));

        var outlet = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Suppliers");

        // A manager picks a supplier when ordering stock.
        outlet.MapGet("/suppliers", async (int outletId, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var list = await db.Suppliers.Include(s => s.Prices).ThenInclude(p => p.Ingredient)
                .Where(s => s.Active && s.CountryCode == o.CountryCode).OrderBy(s => s.Name).ToListAsync();
            return Results.Ok(list.Select(ToDto));
        }).ForOutlet(Roles.Manager);

        // Cooks and managers log what they throw away.
        outlet.MapPost("/waste", async (int outletId, LogWaste req, AppDb db, ClaimsPrincipal user, TimeProvider clock, HttpContext http) =>
        {
            if (req.Quantity <= 0 || req.Quantity > 100_000) return Invalid("Enter how much was thrown away.");
            if (!Enum.IsDefined(req.Reason)) return Invalid("Pick a reason.");
            var o = await db.Outlets.FindAsync(outletId);
            await using var tx = await db.Database.BeginTransactionAsync();
            await StockCounts.LockAsync(db, outletId);
            var stock = await db.StockLevels.Include(s => s.Ingredient).SingleOrDefaultAsync(s => s.OutletId == outletId && s.IngredientId == req.IngredientId);
            if (o is null || stock is null) return Results.NotFound();
            if (req.Quantity > stock.Quantity) return Invalid($"Only {stock.Quantity:0.###} {stock.Ingredient!.Unit} is in stock.");
            var note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim();
            if (note?.Length > 200) return Invalid("Keep the note under 200 characters.");
            if (req.Reason == WasteReason.Other && note is null) return Invalid("Say what happened when the reason is Other.");

            var entry = new WasteEntry
            {
                OutletId = outletId, IngredientId = req.IngredientId, Ingredient = stock.Ingredient, Quantity = req.Quantity, Reason = req.Reason, Note = note,
                UnitCost = await UnitCostAsync(db, o.CountryCode, req.IngredientId), Currency = Countries.Get(o.CountryCode).Currency,
                UserId = user.UserId(), LoggedBy = user.FindFirstValue("display_name") ?? "", At = clock.GetUtcNow(),
            };
            stock.Quantity -= req.Quantity;
            db.Waste.Add(entry);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            http.AuditNote($"{entry.Quantity:0.###} {stock.Ingredient!.Unit} {stock.Ingredient.Name}, {entry.Reason}");
            return Results.Created($"/api/outlets/{outletId}/waste/{entry.Id}", ToDto(entry));
        }).ForOutlet(Roles.Manager, Roles.Cook);

        outlet.MapGet("/waste", async (int outletId, DateOnly? from, DateOnly? to, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            if (Range(from, to, Loyalty.Today(c, clock.GetUtcNow()), 1) is not var (f, t)) return Invalid("Pick a range of up to a year, ending after it starts.");
            var list = (await EntriesAsync(db, o, f, t)).Select(ToDto).ToList();
            var live = list.Where(w => !w.Undone).ToList();
            return Results.Ok(new WasteList(f, t, c.Currency, live.Sum(w => w.Cost ?? 0), live.Count(w => w.Cost is null), list));
        }).ForOutlet(Roles.Manager, Roles.Cook);

        // A mistaken entry: the manager takes it back and the stock returns.
        outlet.MapPost("/waste/{id:int}/undo", async (int outletId, int id, AppDb db, TimeProvider clock) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            await StockCounts.LockAsync(db, outletId);
            var w = await db.Waste.Include(x => x.Ingredient).SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (w is null) return Results.NotFound();
            if (w.UndoneAt is not null) return Results.Conflict("Already taken back.");
            var stock = await db.StockLevels.FindAsync(outletId, w.IngredientId);
            stock!.Quantity += w.Quantity;
            w.UndoneAt = clock.GetUtcNow();
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Ok(ToDto(w));
        }).ForOutlet(Roles.Manager);

        // Head office sees every outlet; a manager sees their own.
        app.MapGet("/api/reports/waste", async (DateOnly? from, DateOnly? to, int? outletId, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var today = Countries.All.Values.Max(c => Loyalty.Today(c, clock.GetUtcNow()));
            if (Range(from, to, today, 7) is not var (f, t)) return Invalid("Pick a range of up to a year, ending after it starts.");
            if (!Roles.IsHeadOffice(user.Role()))
            {
                if (user.Role() != Roles.Manager || (outletId is int asked && asked != user.OutletId())) return Results.Forbid();
                outletId = user.OutletId();
            }
            var outlets = await db.Outlets.Where(o => outletId == null || o.Id == outletId).OrderBy(o => o.Id).ToListAsync();
            var rows = new List<WasteOutletRow>();
            var all = new List<(WasteEntry W, decimal Inr)>();
            foreach (var o in outlets)
            {
                var c = Countries.Get(o.CountryCode);
                var live = (await EntriesAsync(db, o, f, t)).Where(w => w.UndoneAt is null).ToList();
                var priced = live.Select(w => (W: w, Cost: w.UnitCost is decimal u ? Money(u * w.Quantity) : 0m)).ToList();
                var cost = priced.Sum(p => p.Cost);
                rows.Add(new WasteOutletRow(o.Id, o.Name, c.Currency, live.Count, cost, Billing.ToInr(c, cost), live.Count(w => w.UnitCost is null)));
                all.AddRange(priced.Select(p => (p.W, Billing.ToInr(c, p.Cost))));
            }
            var reasons = all.GroupBy(x => x.W.Reason).Select(g => new WasteReasonRow(g.Key.ToString(), g.Count(), g.Sum(x => x.Inr)))
                .OrderByDescending(r => r.CostInr).ToList();
            var items = all.GroupBy(x => x.W.IngredientId)
                .Select(g => new WasteItemRow(g.Key, g.First().W.Ingredient!.Name, g.First().W.Ingredient!.Unit, g.Sum(x => x.W.Quantity), g.Sum(x => x.Inr)))
                .OrderByDescending(r => r.CostInr).ThenByDescending(r => r.Quantity).Take(10).ToList();
            return Results.Ok(new WasteReport(f, t, rows.Sum(r => r.CostInr), rows, reasons, items));
        }).WithTags("Suppliers").RequireAuthorization();
    }

    static async Task<IResult> SaveAsync(int? id, SaveSupplier req, AppDb db, TimeProvider clock)
    {
        var name = req.Name?.Trim() ?? "";
        if (name.Length is 0 or > 80) return Invalid("Give the supplier a name of up to 80 characters.");
        if (req.CountryCode is null || !Countries.All.ContainsKey(req.CountryCode)) return Invalid("Pick Nepal or India.");
        if (req.LeadDays is < 0 or > 60) return Invalid("Delivery takes 0 to 60 days.");
        var prices = req.Prices ?? [];
        if (prices.Any(p => p.UnitPrice <= 0 || p.UnitPrice > 1_000_000)) return Invalid("Each price must be more than zero.");
        if (prices.Select(p => p.IngredientId).Distinct().Count() != prices.Count) return Invalid("List each ingredient once.");
        var ids = prices.Select(p => p.IngredientId).ToList();
        if (await db.Ingredients.CountAsync(i => ids.Contains(i.Id)) != ids.Count) return Invalid("Unknown ingredient.");
        if (await db.Suppliers.AnyAsync(s => s.Id != id && s.CountryCode == req.CountryCode && s.Name == name))
            return Results.Conflict("There is already a supplier with that name in this country.");

        Supplier s;
        if (id is int existing)
        {
            var found = await db.Suppliers.Include(x => x.Prices).SingleOrDefaultAsync(x => x.Id == existing);
            if (found is null) return Results.NotFound();
            // Prices are in the country's currency, so a supplier can't move country.
            if (found.CountryCode != req.CountryCode) return Invalid("A supplier can't move to another country. Add a new one instead.");
            s = found;
            // Update in place: the price rows are keyed by supplier and ingredient.
            var wanted = prices.ToDictionary(p => p.IngredientId, p => p.UnitPrice);
            db.SupplierPrices.RemoveRange(s.Prices.Where(p => !wanted.ContainsKey(p.IngredientId)).ToList());
            foreach (var p in s.Prices.Where(p => wanted.ContainsKey(p.IngredientId) && wanted[p.IngredientId] != p.UnitPrice))
            {
                // Keep the history, so a sudden rise can be flagged on the dishes that use it.
                db.PriceChanges.Add(new SupplierPriceChange { SupplierId = s.Id, IngredientId = p.IngredientId, OldPrice = p.UnitPrice, NewPrice = wanted[p.IngredientId], ChangedAt = clock.GetUtcNow() });
                p.UnitPrice = wanted[p.IngredientId];
            }
            prices = prices.Where(p => !s.Prices.Any(x => x.IngredientId == p.IngredientId)).ToList();
        }
        else
        {
            s = new Supplier { Name = name, CountryCode = req.CountryCode };
            db.Suppliers.Add(s);
        }
        s.Name = name;
        s.Contact = Clean(req.Contact, 80);
        s.Phone = Clean(req.Phone, 20);
        s.Email = Clean(req.Email, 120);
        s.LeadDays = req.LeadDays;
        s.Active = req.Active;
        s.Prices.AddRange(prices.Select(p => new SupplierPrice { IngredientId = p.IngredientId, UnitPrice = p.UnitPrice }));
        await db.SaveChangesAsync();
        await db.Entry(s).Collection(x => x.Prices).Query().Include(p => p.Ingredient).LoadAsync();
        return id is null ? Results.Created($"/api/suppliers/{s.Id}", ToDto(s)) : Results.Ok(ToDto(s));
    }

    static string? Clean(string? v, int max) => string.IsNullOrWhiteSpace(v) ? null : v.Trim()[..Math.Min(v.Trim().Length, max)];
}
