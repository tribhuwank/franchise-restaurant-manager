using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Features;

public record SaveKitchen(string Name, string City, string CountryCode, string Prefix);
public record KitchenSummaryDto(int Id, string Name, string City, string CountryCode, string Currency, string Prefix, int Batches, int ExpiringSoon, int ToSend);
public record KitchenStockDto(int IngredientId, string Name, string Unit, decimal Quantity, decimal UnitCost);
public record BatchDto(int Id, string Code, int IngredientId, string Item, string Unit, decimal Quantity, decimal Remaining, decimal UnitCost,
    DateTimeOffset MadeAt, DateOnly UseBy, int DaysLeft, string Status, string? Note);
public record ToSendLine(int PurchaseOrderId, int IngredientId, string Item, string Unit, decimal Quantity, DateTimeOffset OrderedAt, decimal Available);
public record ToSendDto(int OutletId, string Outlet, IReadOnlyList<ToSendLine> Lines);
public record KitchenDeliveryLineDto(int Id, int IngredientId, string Item, string Unit, decimal Quantity, decimal? ReceivedQuantity, string? BatchCode, DateOnly? UseBy,
    decimal UnitCost, int? PurchaseOrderId);
public record KitchenDeliveryDto(int Id, int KitchenId, string Kitchen, int OutletId, string Outlet, string Status, string Currency, decimal Value,
    DateTimeOffset SentAt, DateTimeOffset? ReceivedAt, string? Note, IReadOnlyList<KitchenDeliveryLineDto> Lines);
public record KitchenDto(KitchenSummaryDto Kitchen, IReadOnlyList<KitchenStockDto> Stock, IReadOnlyList<BatchDto> Batches, IReadOnlyList<ToSendDto> ToSend,
    IReadOnlyList<KitchenDeliveryDto> Deliveries, IReadOnlyList<PrepRecipeDto> Recipes);
public record PrepLineDto(int IngredientId, string Name, string Unit, decimal Quantity);
public record PrepRecipeDto(int Id, int IngredientId, string Item, string Unit, decimal BatchYield, int ShelfLifeDays, string? Method, IReadOnlyList<PrepLineDto> Lines);
public record SavePrepLine(int IngredientId, decimal Quantity);
public record SavePrepRecipe(int IngredientId, decimal BatchYield, int ShelfLifeDays, string? Method, List<SavePrepLine> Lines);
public record GoodsIn(int IngredientId, decimal Quantity, decimal UnitCost, string? Supplier = null);
public record MakeBatch(int IngredientId, int Batches = 1, string? Note = null);
public record DiscardBatch(string Reason);
public record SendLine(int IngredientId, decimal Quantity, int? PurchaseOrderId = null);
public record SendDelivery(int OutletId, List<SendLine> Lines, string? Note = null);
public record ReceiveLine(int LineId, decimal ReceivedQuantity);
public record ReceiveDelivery(List<ReceiveLine>? Lines = null);
/// <param name="HasKitchen">A central kitchen serves this outlet's country, so its orders arrive as deliveries.</param>
public record OutletKitchenDeliveriesDto(IReadOnlyList<KitchenDeliveryDto> Deliveries, IReadOnlyList<KitchenDeliveryLineDto> UseSoon, bool HasKitchen);

/// <summary>
/// Central kitchens: they buy raw ingredients, make prepared items (sauces, doughs, bases) in batches with a code and a use-by date,
/// and send them to the outlets in their country, oldest batch first. Outlets order from the kitchen with an ordinary purchase order
/// (no supplier), receive the delivery into stock, and owe head office for it at cost (plus Kitchen:MarkupPercent).
/// </summary>
public static class CentralKitchen
{
    /// <summary>Batches this close to their use-by date show as "use soon".</summary>
    public const int SoonDays = 2;

    static decimal R(decimal v, int places = 2) => Math.Round(v, places, MidpointRounding.AwayFromZero);
    static IResult Problem(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["kitchen"] = [message] });

    static KitchenDeliveryDto ToDto(KitchenDelivery d, string kitchen, string outlet) => new(d.Id, d.KitchenId, kitchen, d.OutletId, outlet, d.Status.ToString(), d.Currency,
        R(d.Lines.Sum(l => (l.ReceivedQuantity ?? l.Quantity) * l.UnitCost)), d.SentAt, d.ReceivedAt, d.Note,
        d.Lines.OrderBy(l => l.Id).Select(l => new KitchenDeliveryLineDto(l.Id, l.IngredientId, l.Ingredient?.Name ?? "", l.Ingredient?.Unit ?? "", l.Quantity, l.ReceivedQuantity,
            l.BatchCode, l.UseBy, l.UnitCost, l.PurchaseOrderId)).ToList());

    static PrepRecipeDto ToDto(PrepRecipe r) => new(r.Id, r.IngredientId, r.Ingredient?.Name ?? "", r.Ingredient?.Unit ?? "", r.BatchYield, r.ShelfLifeDays, r.Method,
        r.Lines.Select(l => new PrepLineDto(l.IngredientId, l.Ingredient?.Name ?? "", l.Ingredient?.Unit ?? "", l.Quantity)).ToList());

    static async Task<List<KitchenDeliveryDto>> DeliveriesAsync(AppDb db, IQueryable<KitchenDelivery> q, int take = 30)
    {
        var list = await q.Include(d => d.Lines).ThenInclude(l => l.Ingredient).OrderBy(d => d.Status == KitchenDeliveryStatus.Sent ? 0 : 1)
            .ThenByDescending(d => d.SentAt).Take(take).ToListAsync();
        var kitchens = await db.Kitchens.ToDictionaryAsync(k => k.Id, k => k.Name);
        var outlets = await db.Outlets.ToDictionaryAsync(o => o.Id, o => o.Name);
        return list.Select(d => ToDto(d, kitchens.GetValueOrDefault(d.KitchenId, ""), outlets.GetValueOrDefault(d.OutletId, ""))).ToList();
    }

    /// <summary>What a kitchen can send of an item today: good batches not past their use-by date, else its raw stock.</summary>
    static async Task<Dictionary<int, decimal>> AvailableAsync(AppDb db, Kitchen k, DateOnly today)
    {
        var batches = await db.KitchenBatches.Where(b => b.KitchenId == k.Id && b.Status == BatchStatus.Good && b.Remaining > 0 && b.UseBy >= today)
            .GroupBy(b => b.IngredientId).Select(x => new { x.Key, Qty = x.Sum(b => b.Remaining) }).ToDictionaryAsync(x => x.Key, x => x.Qty);
        foreach (var s in await db.KitchenStock.Where(s => s.KitchenId == k.Id && s.Quantity > 0).ToListAsync())
            batches[s.IngredientId] = batches.GetValueOrDefault(s.IngredientId) + s.Quantity;
        return batches;
    }

    static async Task<KitchenSummaryDto> SummaryAsync(AppDb db, Kitchen k, DateTimeOffset now)
    {
        var c = Countries.Get(k.CountryCode);
        var today = Loyalty.Today(c, now);
        var soon = today.AddDays(SoonDays);
        var good = await db.KitchenBatches.Where(b => b.KitchenId == k.Id && b.Status == BatchStatus.Good && b.Remaining > 0).ToListAsync();
        var toSend = await db.PurchaseOrders.CountAsync(p => p.SupplierId == null && p.Status == PurchaseOrderStatus.Ordered
            && db.Outlets.Any(o => o.Id == p.OutletId && o.CountryCode == k.CountryCode)
            && !db.Set<KitchenDeliveryLine>().Any(l => l.PurchaseOrderId == p.Id && db.KitchenDeliveries.Any(d => d.Id == l.KitchenDeliveryId && d.Status != KitchenDeliveryStatus.Cancelled)));
        return new KitchenSummaryDto(k.Id, k.Name, k.City, k.CountryCode, c.Currency, k.Prefix, good.Count, good.Count(b => b.UseBy <= soon), toSend);
    }

    static async Task<KitchenDto> BuildAsync(AppDb db, Kitchen k, DateTimeOffset now)
    {
        var c = Countries.Get(k.CountryCode);
        var today = Loyalty.Today(c, now);
        var stock = (await db.KitchenStock.Include(s => s.Ingredient).Where(s => s.KitchenId == k.Id).ToListAsync())
            .OrderBy(s => s.Ingredient!.Name).Select(s => new KitchenStockDto(s.IngredientId, s.Ingredient!.Name, s.Ingredient.Unit, s.Quantity, R(s.UnitCost, 4))).ToList();
        var batches = (await db.KitchenBatches.Include(b => b.Ingredient).Where(b => b.KitchenId == k.Id && (b.Remaining > 0 || b.MadeAt >= now.AddDays(-14)))
            .OrderBy(b => b.Status == BatchStatus.Good ? 0 : 1).ThenBy(b => b.UseBy).ThenBy(b => b.Id).Take(200).ToListAsync())
            .Select(b => new BatchDto(b.Id, b.Code, b.IngredientId, b.Ingredient!.Name, b.Ingredient.Unit, b.Quantity, b.Remaining, R(b.UnitCost, 4), b.MadeAt, b.UseBy,
                b.UseBy.DayNumber - today.DayNumber, b.Status.ToString(), b.Note)).ToList();
        var available = await AvailableAsync(db, k, today);
        var sent = db.Set<KitchenDeliveryLine>().Where(l => l.PurchaseOrderId != null && db.KitchenDeliveries.Any(d => d.Id == l.KitchenDeliveryId && d.Status != KitchenDeliveryStatus.Cancelled))
            .Select(l => l.PurchaseOrderId!.Value);
        var orders = await db.PurchaseOrders.Include(p => p.Ingredient).Where(p => p.SupplierId == null && p.Status == PurchaseOrderStatus.Ordered && !sent.Contains(p.Id))
            .Join(db.Outlets.Where(o => o.CountryCode == k.CountryCode), p => p.OutletId, o => o.Id, (p, o) => new { p, o.Name }).ToListAsync();
        var toSend = orders.GroupBy(x => (x.p.OutletId, x.Name)).OrderBy(x => x.Key.Name)
            .Select(x => new ToSendDto(x.Key.OutletId, x.Key.Name, x.OrderBy(y => y.p.OrderedAt).Select(y => new ToSendLine(y.p.Id, y.p.IngredientId, y.p.Ingredient!.Name, y.p.Ingredient.Unit,
                y.p.Quantity, y.p.OrderedAt, available.GetValueOrDefault(y.p.IngredientId))).ToList())).ToList();
        var recipes = (await db.PrepRecipes.Include(r => r.Ingredient).Include(r => r.Lines).ThenInclude(l => l.Ingredient).ToListAsync()).OrderBy(r => r.Ingredient!.Name).Select(ToDto).ToList();
        return new KitchenDto(await SummaryAsync(db, k, now), stock, batches, toSend, await DeliveriesAsync(db, db.KitchenDeliveries.Where(d => d.KitchenId == k.Id)), recipes);
    }

    static decimal Markup(IConfiguration cfg) => Math.Clamp(cfg.GetValue<decimal?>("Kitchen:MarkupPercent") ?? 0, 0, 100);

    public static void Map(IEndpointRouteBuilder app)
    {
        var hq = app.MapGroup("/api/kitchens").WithTags("Central kitchen").RequireAuthorization(Access.HeadOfficePolicy);

        hq.MapGet("/", async (AppDb db, TimeProvider clock) =>
        {
            var list = new List<KitchenSummaryDto>();
            foreach (var k in await db.Kitchens.Where(k => k.Active).OrderBy(k => k.CountryCode).ThenBy(k => k.Name).ToListAsync()) list.Add(await SummaryAsync(db, k, clock.GetUtcNow()));
            return list;
        });

        hq.MapPost("/", async (SaveKitchen req, AppDb db, TimeProvider clock) =>
        {
            var name = req.Name?.Trim() ?? "";
            var prefix = (req.Prefix ?? "").Trim().ToUpperInvariant();
            if (name.Length is < 2 or > 80 || string.IsNullOrWhiteSpace(req.City)) return Problem("Give the kitchen a name and a city.");
            if (!Countries.All.ContainsKey(req.CountryCode ?? "")) return Problem("Choose Nepal or India.");
            if (prefix.Length is < 2 or > 4 || !prefix.All(char.IsLetter)) return Problem("Use 2 to 4 letters for batch codes, such as KTM.");
            if (await db.Kitchens.AnyAsync(k => k.Prefix == prefix)) return Problem("Another kitchen already uses those letters.");
            var k = new Kitchen { Name = name, City = req.City.Trim(), CountryCode = req.CountryCode!, Prefix = prefix };
            db.Kitchens.Add(k);
            await db.SaveChangesAsync();
            return Results.Created($"/api/kitchens/{k.Id}", await SummaryAsync(db, k, clock.GetUtcNow()));
        });

        hq.MapGet("/{id:int}", async (int id, AppDb db, TimeProvider clock) =>
            await db.Kitchens.FindAsync(id) is { } k ? Results.Ok(await BuildAsync(db, k, clock.GetUtcNow())) : Results.NotFound());

        // ---- Recipes for prepared items (shared by all kitchens) ----
        hq.MapGet("/recipes", async (AppDb db) =>
            (await db.PrepRecipes.Include(r => r.Ingredient).Include(r => r.Lines).ThenInclude(l => l.Ingredient).ToListAsync()).OrderBy(r => r.Ingredient!.Name).Select(ToDto));

        hq.MapPut("/recipes", async (SavePrepRecipe req, AppDb db) =>
        {
            if (await db.Ingredients.FindAsync(req.IngredientId) is null) return Results.NotFound();
            if (req.BatchYield <= 0 || req.ShelfLifeDays is < 1 or > 365) return Problem("A batch must make something and keep for 1 to 365 days.");
            if (req.Lines is not { Count: > 0 } || req.Lines.Any(l => l.Quantity <= 0 || l.IngredientId == req.IngredientId)) return Problem("List what one batch uses, each with a quantity.");
            var ids = req.Lines.Select(l => l.IngredientId).Distinct().ToList();
            if (await db.Ingredients.CountAsync(i => ids.Contains(i.Id)) != ids.Count) return Problem("One of the ingredients doesn't exist.");
            var r = await db.PrepRecipes.Include(x => x.Lines).SingleOrDefaultAsync(x => x.IngredientId == req.IngredientId);
            if (r is null) { r = new PrepRecipe { IngredientId = req.IngredientId }; db.PrepRecipes.Add(r); }
            (r.BatchYield, r.ShelfLifeDays, r.Method) = (req.BatchYield, req.ShelfLifeDays, string.IsNullOrWhiteSpace(req.Method) ? null : req.Method.Trim()[..Math.Min(1000, req.Method.Trim().Length)]);
            r.Lines.Clear();
            foreach (var l in req.Lines.GroupBy(l => l.IngredientId)) r.Lines.Add(new PrepRecipeLine { IngredientId = l.Key, Quantity = l.Sum(x => x.Quantity) });
            await db.SaveChangesAsync();
            return Results.Ok(ToDto((await db.PrepRecipes.Include(x => x.Ingredient).Include(x => x.Lines).ThenInclude(l => l.Ingredient).SingleAsync(x => x.Id == r.Id))));
        });

        // ---- Raw ingredients in ----
        hq.MapPost("/{id:int}/goods-in", async (int id, GoodsIn req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var k = await db.Kitchens.FindAsync(id);
            if (k is null || await db.Ingredients.FindAsync(req.IngredientId) is null) return Results.NotFound();
            if (req.Quantity <= 0 || req.UnitCost < 0) return Problem("Enter the quantity and what it cost per unit.");
            var s = await db.KitchenStock.FindAsync(id, req.IngredientId);
            if (s is null) { s = new KitchenStock { KitchenId = id, IngredientId = req.IngredientId }; db.KitchenStock.Add(s); }
            // Average cost: what's on hand is valued at the mix of what it cost.
            s.UnitCost = s.Quantity + req.Quantity == 0 ? req.UnitCost : (Math.Max(0, s.Quantity) * s.UnitCost + req.Quantity * req.UnitCost) / (Math.Max(0, s.Quantity) + req.Quantity);
            s.Quantity += req.Quantity;
            db.KitchenGoodsIn.Add(new KitchenGoodsIn { KitchenId = id, IngredientId = req.IngredientId, Quantity = req.Quantity, UnitCost = req.UnitCost,
                Supplier = string.IsNullOrWhiteSpace(req.Supplier) ? null : req.Supplier.Trim()[..Math.Min(80, req.Supplier.Trim().Length)], At = clock.GetUtcNow(), UserId = user.UserId() });
            await db.SaveChangesAsync();
            return Results.Ok(await BuildAsync(db, k, clock.GetUtcNow()));
        });

        // ---- Production ----
        hq.MapPost("/{id:int}/batches", async (int id, MakeBatch req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var k = await db.Kitchens.FindAsync(id);
            if (k is null) return Results.NotFound();
            var r = await db.PrepRecipes.Include(x => x.Ingredient).Include(x => x.Lines).ThenInclude(l => l.Ingredient).SingleOrDefaultAsync(x => x.IngredientId == req.IngredientId);
            if (r is null) return Problem("There's no kitchen recipe for that item yet.");
            if (req.Batches is < 1 or > 50) return Problem("Make 1 to 50 batches at a time.");
            var stock = await db.KitchenStock.Where(s => s.KitchenId == id).ToDictionaryAsync(s => s.IngredientId);
            var short_ = r.Lines.Where(l => stock.GetValueOrDefault(l.IngredientId)?.Quantity < l.Quantity * req.Batches || !stock.ContainsKey(l.IngredientId))
                .Select(l => $"{l.Ingredient!.Name} (need {l.Quantity * req.Batches:0.###} {l.Ingredient.Unit}, have {stock.GetValueOrDefault(l.IngredientId)?.Quantity ?? 0:0.###})").ToList();
            if (short_.Count > 0) return Problem($"Not enough in the kitchen: {string.Join(", ", short_)}. Book the goods in first.");
            var now = clock.GetUtcNow();
            var c = Countries.Get(k.CountryCode);
            var today = Loyalty.Today(c, now);
            decimal cost = 0;
            foreach (var l in r.Lines)
            {
                var s = stock[l.IngredientId];
                s.Quantity -= l.Quantity * req.Batches;
                cost += l.Quantity * req.Batches * s.UnitCost;
            }
            var made = r.BatchYield * req.Batches;
            var prefix = $"{k.Prefix}-{today:yyMMdd}-";
            var seq = await db.KitchenBatches.CountAsync(b => b.Code.StartsWith(prefix)) + 1;
            var batch = new KitchenBatch
            {
                KitchenId = id, IngredientId = r.IngredientId, Code = $"{prefix}{seq:D2}", Quantity = made, Remaining = made, UnitCost = made == 0 ? 0 : cost / made,
                MadeAt = now, UseBy = today.AddDays(r.ShelfLifeDays), Status = BatchStatus.Good, MadeByUserId = user.UserId(),
                Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim()[..Math.Min(200, req.Note.Trim().Length)],
            };
            db.KitchenBatches.Add(batch);
            await db.SaveChangesAsync();
            return Results.Created($"/api/kitchens/{id}/batches/{batch.Id}", await BuildAsync(db, k, now));
        });

        hq.MapPost("/{id:int}/batches/{batchId:int}/discard", async (int id, int batchId, DiscardBatch req, AppDb db, TimeProvider clock, HttpContext http) =>
        {
            var k = await db.Kitchens.FindAsync(id);
            var b = await db.KitchenBatches.SingleOrDefaultAsync(x => x.Id == batchId && x.KitchenId == id);
            if (k is null || b is null) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(req.Reason)) return Problem("Say why it's being thrown away.");
            if (b.Status == BatchStatus.Discarded) return Results.Conflict("Already thrown away.");
            http.AuditNote($"discard batch {b.Code} ({b.Remaining}): {req.Reason}");
            b.Status = BatchStatus.Discarded;
            var note = $"Thrown away ({b.Remaining:0.###} left): {req.Reason.Trim()}";
            b.Note = note[..Math.Min(200, note.Length)];
            b.Remaining = 0;
            await db.SaveChangesAsync();
            return Results.Ok(await BuildAsync(db, k, clock.GetUtcNow()));
        });

        // ---- Sending to outlets ----
        hq.MapPost("/{id:int}/deliveries", async (int id, SendDelivery req, AppDb db, ClaimsPrincipal user, TimeProvider clock, IConfiguration cfg) =>
        {
            var k = await db.Kitchens.FindAsync(id);
            if (k is null) return Results.NotFound();
            var o = await db.Outlets.FindAsync(req.OutletId);
            if (o is null || o.CountryCode != k.CountryCode) return Problem("Send only to outlets in the kitchen's country.");
            if (req.Lines is not { Count: > 0 and <= 50 } || req.Lines.Any(l => l.Quantity <= 0)) return Problem("Add what to send, each with a quantity.");
            var now = clock.GetUtcNow();
            var c = Countries.Get(k.CountryCode);
            var today = Loyalty.Today(c, now);
            var markup = 1 + Markup(cfg) / 100m;
            var poIds = req.Lines.Where(l => l.PurchaseOrderId != null).Select(l => l.PurchaseOrderId!.Value).ToList();
            var pos = await db.PurchaseOrders.Where(p => poIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
            foreach (var l in req.Lines.Where(l => l.PurchaseOrderId is int))
            {
                if (!pos.TryGetValue(l.PurchaseOrderId!.Value, out var po) || po.OutletId != o.Id || po.SupplierId != null || po.IngredientId != l.IngredientId || po.Status != PurchaseOrderStatus.Ordered)
                    return Problem("One of the outlet's orders doesn't match what's being sent, or was already received.");
                if (await db.Set<KitchenDeliveryLine>().AnyAsync(x => x.PurchaseOrderId == po.Id && db.KitchenDeliveries.Any(d => d.Id == x.KitchenDeliveryId && d.Status != KitchenDeliveryStatus.Cancelled)))
                    return Results.Conflict("That order is already on its way.");
            }

            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(7, {id})");
            var delivery = new KitchenDelivery { KitchenId = id, OutletId = o.Id, Currency = c.Currency, Status = KitchenDeliveryStatus.Sent, SentAt = now, SentByUserId = user.UserId(),
                Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim()[..Math.Min(200, req.Note.Trim().Length)] };
            var names = await db.Ingredients.ToDictionaryAsync(i => i.Id, i => i.Name);
            foreach (var l in req.Lines)
            {
                var need = l.Quantity;
                // Oldest use-by first, never anything already past it.
                foreach (var b in await db.KitchenBatches.Where(b => b.KitchenId == id && b.IngredientId == l.IngredientId && b.Status == BatchStatus.Good && b.Remaining > 0 && b.UseBy >= today)
                    .OrderBy(b => b.UseBy).ThenBy(b => b.Id).ToListAsync())
                {
                    if (need <= 0) break;
                    var take = Math.Min(need, b.Remaining);
                    b.Remaining -= take;
                    need -= take;
                    delivery.Lines.Add(new KitchenDeliveryLine { IngredientId = l.IngredientId, BatchId = b.Id, BatchCode = b.Code, UseBy = b.UseBy, Quantity = take,
                        UnitCost = R(b.UnitCost * markup, 4), PurchaseOrderId = l.PurchaseOrderId });
                }
                if (need > 0 && await db.KitchenStock.FindAsync(id, l.IngredientId) is { Quantity: > 0 } raw)
                {
                    var take = Math.Min(need, raw.Quantity);
                    raw.Quantity -= take;
                    need -= take;
                    delivery.Lines.Add(new KitchenDeliveryLine { IngredientId = l.IngredientId, Quantity = take, UnitCost = R(raw.UnitCost * markup, 4), PurchaseOrderId = l.PurchaseOrderId });
                }
                if (need > 0) return Problem($"Not enough {names.GetValueOrDefault(l.IngredientId, "stock")} in the kitchen: {need:0.###} short. Make another batch first.");
            }
            db.KitchenDeliveries.Add(delivery);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Created($"/api/kitchens/{id}/deliveries/{delivery.Id}", await BuildAsync(db, k, now));
        });

        hq.MapPost("/{id:int}/deliveries/{deliveryId:int}/cancel", async (int id, int deliveryId, AppDb db, TimeProvider clock) =>
        {
            var k = await db.Kitchens.FindAsync(id);
            var d = await db.KitchenDeliveries.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == deliveryId && x.KitchenId == id);
            if (k is null || d is null) return Results.NotFound();
            if (d.Status != KitchenDeliveryStatus.Sent) return Results.Conflict("Only a delivery that hasn't been received can be cancelled.");
            // Everything goes back where it came from.
            foreach (var l in d.Lines)
            {
                if (l.BatchId is int bid && await db.KitchenBatches.FindAsync(bid) is { } b) b.Remaining += l.Quantity;
                else if (await db.KitchenStock.FindAsync(id, l.IngredientId) is { } s) s.Quantity += l.Quantity;
            }
            d.Status = KitchenDeliveryStatus.Cancelled;
            await db.SaveChangesAsync();
            return Results.Ok(await BuildAsync(db, k, clock.GetUtcNow()));
        });

        // ---- The outlet's side ----
        var outlet = app.MapGroup("/api/outlets/{outletId:int}/kitchen-deliveries").WithTags("Central kitchen").ForOutlet(Roles.Manager, Roles.Cook);

        outlet.MapGet("/", async (int outletId, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var today = Loyalty.Today(Countries.Get(o.CountryCode), clock.GetUtcNow());
            var deliveries = await DeliveriesAsync(db, db.KitchenDeliveries.Where(d => d.OutletId == outletId && d.Status != KitchenDeliveryStatus.Cancelled), 20);
            // Kitchen-made goods received recently that reach their use-by date soon (or already have).
            var soon = deliveries.Where(d => d.Status == "Received" && d.ReceivedAt >= clock.GetUtcNow().AddDays(-30))
                .SelectMany(d => d.Lines).Where(l => l.UseBy is { } u && u <= today.AddDays(SoonDays)).OrderBy(l => l.UseBy).ToList();
            return Results.Ok(new OutletKitchenDeliveriesDto(deliveries, soon, await db.Kitchens.AnyAsync(k => k.Active && k.CountryCode == o.CountryCode)));
        });

        outlet.MapPost("/{id:int}/receive", async (int outletId, int id, ReceiveDelivery req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var d = await db.KitchenDeliveries.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (d is null) return Results.NotFound();
            if (d.Status != KitchenDeliveryStatus.Sent) return Results.Conflict(d.Status == KitchenDeliveryStatus.Received ? "Already received." : "This delivery was cancelled.");
            var given = req.Lines?.ToDictionary(l => l.LineId, l => l.ReceivedQuantity) ?? [];
            if (given.Any(g => g.Value < 0 || d.Lines.All(l => l.Id != g.Key)) || d.Lines.Any(l => given.TryGetValue(l.Id, out var q) && q > l.Quantity))
                return Problem("Received amounts must be between nothing and what was sent.");
            var now = clock.GetUtcNow();
            foreach (var l in d.Lines)
            {
                l.ReceivedQuantity = given.TryGetValue(l.Id, out var q) ? q : l.Quantity;
                var stock = await db.StockLevels.FindAsync(outletId, l.IngredientId);
                if (stock is null) { stock = new StockLevel { OutletId = outletId, IngredientId = l.IngredientId }; db.StockLevels.Add(stock); }
                stock.Quantity += l.ReceivedQuantity.Value;
            }
            // The outlet's orders from the kitchen are filled. Priced through the delivery, so they carry no supplier price of their own.
            foreach (var poId in d.Lines.Where(l => l.PurchaseOrderId != null).Select(l => l.PurchaseOrderId!.Value).Distinct())
                if (await db.PurchaseOrders.FindAsync(poId) is { Status: PurchaseOrderStatus.Ordered } po) { po.Status = PurchaseOrderStatus.Received; po.ReceivedAt = now; }
            d.Status = KitchenDeliveryStatus.Received;
            d.ReceivedAt = now;
            d.ReceivedByUserId = user.UserId();
            await db.SaveChangesAsync();
            return Results.Ok((await DeliveriesAsync(db, db.KitchenDeliveries.Where(x => x.Id == id), 1)).Single());
        });
    }
}
