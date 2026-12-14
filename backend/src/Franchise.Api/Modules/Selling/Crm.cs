using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Modules.Growth;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record GuestBrief(int? Id, string Name, string Tier, bool Vip, string[] Allergies);
public record GuestCard(int Id, string Name, string Phone, string Tier, bool Vip, string[] Allergies, string? Preferences, string? Note,
    int Visits, int Points, decimal PointsValue, bool CanRedeem, decimal Spent, int Orders, DateTimeOffset? LastVisitAt,
    IReadOnlyList<FavouriteDish> Favourites, bool MarketingOptIn);
public record FavouriteDish(int MenuItemId, string Name, int Times);
public record CrmTable(int Id, string Name, int Seats, string Area, string State, int? TabId, int Covers, DateTimeOffset? OpenedAt, int Minutes,
    decimal Total, GuestBrief? Guest, string? Call, string? Note);
public record CrmQueueItem(string Kind, int Id, string Name, string? Phone, int Party, DateTimeOffset At, int Minutes, int? QuoteMinutes, string? Note,
    GuestBrief? Guest, string Status);
public record CrmOrder(int Id, int Number, string Type, string Stage, string? TableName, int? TabId, DateTimeOffset At, int Minutes, string Items,
    int ItemCount, decimal Total, string? Note, string? Guest, string? Channel);
public record CrmKpis(int ActiveGuests, int TablesBusy, int TablesFree, decimal AvgSpendPerCover, int VipShare, int ActiveOrders, int PointsRedeemedToday,
    int AvgTurnMinutes, decimal SalesToday);
public record CrmBoard(string Currency, string CountryCode, CrmKpis Kpis, IReadOnlyList<string> Areas, IReadOnlyList<CrmTable> Tables,
    IReadOnlyList<CrmQueueItem> Queue, IReadOnlyList<CrmOrder> Orders);

public record NewGuest(string Phone, string? Name);
public record SaveGuest(string? Name, string[]? Allergies, string? Preferences, bool Vip, string? Note);
public record SetTabGuest(int? CustomerId, string? GuestName);
public record ConciergeAsk(int? CustomerId = null, int? TabId = null, string? Question = null);
public record ConciergeTip(string Kind, string Title, string Text, int[] DishIds, string? WhatsApp = null);
public record ConciergeReply(string Source, IReadOnlyList<ConciergeTip> Tips, string? Answer);

/// <summary>
/// Front of house for the outlet: the live floor with who is at each table, the waitlist and today's bookings, guest profiles with
/// allergies and likes, the order pipeline (ordered, firing, plated, served) and a concierge that suggests what to do next.
/// The concierge works from rules; when Ai:OllamaUrl and Ai:Model point at a local Ollama it adds a free-text answer too.
/// </summary>
public static class Crm
{
    /// <summary>Guest tier by visits: New, Regular (3+), Gold (10+), Platinum (25+).</summary>
    public static string Tier(int visits) => visits >= 25 ? "Platinum" : visits >= 10 ? "Gold" : visits >= 3 ? "Regular" : "New";

    static readonly int[] Milestones = [5, 10, 25, 50, 100];

    /// <summary>Where an order is in the kitchen, in the words front of house uses.</summary>
    public static string Stage(OrderStatus s) => s switch
    {
        OrderStatus.New => "Ordered",
        OrderStatus.Preparing => "Firing",
        OrderStatus.Ready => "Plated",
        OrderStatus.Served => "Served",
        _ => s.ToString(),
    };

    static GuestBrief Brief(Customer c) => new(c.Id, c.Name ?? "Member " + c.Phone[^4..], Tier(c.Visits), c.Vip, Allergens.Parse(c.Allergies));

    static int Mins(DateTimeOffset from, DateTimeOffset now) => Math.Max(0, (int)(now - from).TotalMinutes);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Front of house").ForOutlet(Roles.Manager, Roles.Cashier);

        g.MapGet("/crm", async (int outletId, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var now = clock.GetUtcNow();
            var (start, end) = Pos.DayBounds(c, Pos.Today(c, now));

            var tables = await db.Tables.Where(t => t.OutletId == outletId && t.Active).OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync();
            var tabs = await db.Tabs.Where(t => t.OutletId == outletId && t.Status == TabStatus.Open).ToListAsync();
            var tabIds = tabs.Select(t => t.Id).ToList();
            var tabOrders = await db.Orders.Include(x => x.Lines).Where(x => x.TabId != null && tabIds.Contains(x.TabId.Value)).ToListAsync();
            var guestIds = tabs.Where(t => t.CustomerId != null).Select(t => t.CustomerId!.Value).ToList();

            var waits = await db.WaitList.Where(w => w.OutletId == outletId && (w.Status == WaitStatus.Waiting || w.Status == WaitStatus.Notified))
                .OrderBy(w => w.AddedAt).ToListAsync();
            var bookings = await db.Reservations.Where(r => r.OutletId == outletId && r.Status == BookingStatus.Booked && r.At >= start && r.At < end)
                .OrderBy(r => r.At).ToListAsync();
            var phones = waits.Where(w => w.Phone != null).Select(w => w.Phone!).Concat(bookings.Select(b => b.Phone)).Distinct().ToList();
            var guests = await db.Customers.Where(x => guestIds.Contains(x.Id) || (x.CountryCode == o.CountryCode && phones.Contains(x.Phone))).ToListAsync();
            GuestBrief? ByPhone(string? p) => p is null ? null : guests.FirstOrDefault(x => x.Phone == p && x.CountryCode == o.CountryCode) is { } m ? Brief(m) : null;

            var rows = tables.Select(t =>
            {
                var tab = tabs.FirstOrDefault(x => x.TableId == t.Id);
                if (tab is null) return new CrmTable(t.Id, t.Name, t.Seats, t.Area ?? "Main floor", "Free", null, 0, null, 0, 0, null, t.CallKind, null);
                var mine = tabOrders.Where(x => x.TabId == tab.Id).ToList();
                var rounds = mine.Where(x => x.Kind == OrderKind.TabRound && x.Status != OrderStatus.Cancelled).ToList();
                var state = mine.Any(x => x.Kind == OrderKind.TabBill && x.Status == OrderStatus.AwaitingPayment) || t.CallKind == "bill" ? "Billing"
                    : rounds.Count == 0 ? "Seated"
                    : rounds.Any(x => x.Status is OrderStatus.New or OrderStatus.Preparing) ? "InKitchen"
                    : "Served";
                var guest = tab.CustomerId is int gid && guests.FirstOrDefault(x => x.Id == gid) is { } gc ? Brief(gc)
                    : tab.GuestName is { } gn ? new GuestBrief(null, gn, "Guest", false, []) : null;
                var note = rounds.Where(x => x.Note != null).OrderByDescending(x => x.Id).Select(x => x.Note).FirstOrDefault();
                return new CrmTable(t.Id, t.Name, t.Seats, t.Area ?? "Main floor", state, tab.Id, tab.Covers, tab.OpenedAt, Mins(tab.OpenedAt, now),
                    rounds.Sum(x => x.Total), guest, t.CallKind, note);
            }).ToList();

            var queue = waits.Select(w => new CrmQueueItem("Waitlist", w.Id, w.Name, w.Phone, w.PartySize, w.AddedAt, Mins(w.AddedAt, now), w.QuoteMinutes, null,
                    ByPhone(w.Phone), w.Status.ToString()))
                .Concat(bookings.Select(b => new CrmQueueItem("Booking", b.Id, b.Name, b.Phone, b.PartySize, b.At, (int)(b.At - now).TotalMinutes, null, b.Note,
                    ByPhone(b.Phone), b.Status.ToString())))
                .ToList();

            // The order pipeline: what the kitchen has now, plus what was served in the last 45 minutes.
            var recent = now.AddMinutes(-45);
            var live = await db.Orders.Include(x => x.Lines)
                .Where(x => x.OutletId == outletId && x.Kind != OrderKind.TabBill && x.CreatedAt >= start
                    && (x.Status == OrderStatus.New || x.Status == OrderStatus.Preparing || x.Status == OrderStatus.Ready
                        || (x.Status == OrderStatus.Served && x.UpdatedAt >= recent)))
                .OrderBy(x => x.CreatedAt).Take(120).ToListAsync();
            var liveGuests = live.Where(x => x.CustomerId != null).Select(x => x.CustomerId!.Value).Except(guests.Select(x => x.Id)).ToList();
            if (liveGuests.Count > 0) guests.AddRange(await db.Customers.Where(x => liveGuests.Contains(x.Id)).ToListAsync());
            string? GuestOf(Order x) =>
                x.TabId is int tid && rows.FirstOrDefault(r => r.TabId == tid)?.Guest is { } gb ? gb.Name
                : x.CustomerId is int cid && guests.FirstOrDefault(m => m.Id == cid) is { } m ? m.Name ?? m.Phone
                : x.ContactName;
            var orders = live.Select(x => new CrmOrder(x.Id, x.Number, x.Type.ToString(), Stage(x.Status), x.TableName, x.TabId, x.CreatedAt, Mins(x.CreatedAt, now),
                string.Join(", ", x.Lines.Select(l => $"{l.Quantity}× {l.Name}")), x.Lines.Sum(l => l.Quantity), x.Total, x.Note, GuestOf(x), x.Channel)).ToList();

            // Today: what was paid and how many sat down, for spend per cover.
            var paid = await db.Orders.Where(x => x.OutletId == outletId && x.CreatedAt >= start && x.CreatedAt < end && x.Kind != OrderKind.TabRound
                && x.Status != OrderStatus.Cancelled && x.Status != OrderStatus.AwaitingPayment)
                .Select(x => new { x.Total, x.Type, x.PointsRedeemed, x.Kind }).ToListAsync();
            var covers = await db.Tabs.Where(t => t.OutletId == outletId && t.OpenedAt >= start && t.OpenedAt < end && t.Status != TabStatus.Cancelled).SumAsync(t => (int?)t.Covers) ?? 0;
            var dineIn = paid.Where(x => x.Type == OrderType.DineIn).Sum(x => x.Total);
            var turns = await db.Tabs.Where(t => t.OutletId == outletId && t.Status == TabStatus.Closed && t.ClosedAt != null && t.OpenedAt >= now.AddDays(-28))
                .Select(t => new { t.OpenedAt, t.ClosedAt }).ToListAsync();
            var turn = turns.Count < 3 ? 60 : (int)Math.Round(turns.Average(t => (t.ClosedAt!.Value - t.OpenedAt).TotalMinutes));
            var busy = rows.Where(r => r.TabId != null).ToList();
            var kpis = new CrmKpis(busy.Sum(r => r.Covers), busy.Count, rows.Count - busy.Count,
                covers == 0 ? 0 : Math.Round(dineIn / covers, 2),
                busy.Count == 0 ? 0 : (int)Math.Round(100.0 * busy.Count(r => r.Guest is { Vip: true } || r.Guest?.Tier is "Gold" or "Platinum" or "Regular") / busy.Count),
                orders.Count(x => x.Stage != "Served"), paid.Sum(x => x.PointsRedeemed), Math.Clamp(turn, 20, 240), paid.Sum(x => x.Total));

            var areas = rows.Select(r => r.Area).Distinct().ToList();
            return Results.Ok(new CrmBoard(c.Currency, o.CountryCode, kpis, areas, rows, queue, orders));
        });

        // Guests: find, add at the door, see their profile, and keep their allergies and likes.
        g.MapGet("/guests", async (int outletId, string? q, AppDb db) =>
        {
            var cc = await db.Outlets.Where(x => x.Id == outletId).Select(x => x.CountryCode).SingleOrDefaultAsync();
            if (cc is null) return Results.NotFound();
            var t = q?.Trim() ?? "";
            if (t.Length < 2) return Results.Ok(Array.Empty<GuestBrief>());
            var digits = new string(t.Where(char.IsDigit).ToArray());
            var list = await db.Customers.Where(x => x.CountryCode == cc
                    && ((digits.Length >= 3 && x.Phone.Contains(digits)) || (x.Name != null && EF.Functions.ILike(x.Name, "%" + t + "%"))))
                .OrderByDescending(x => x.LastVisitAt).Take(12).ToListAsync();
            return Results.Ok(list.Select(x => new { Guest = Brief(x), x.Phone, x.Visits }));
        });

        g.MapPost("/guests", async (int outletId, NewGuest req, AppDb db, TimeProvider clock, Settings settings) =>
        {
            var cc = await db.Outlets.Where(x => x.Id == outletId).Select(x => x.CountryCode).SingleOrDefaultAsync();
            if (cc is null) return Results.NotFound();
            var phone = Loyalty.NormalizePhone(cc, req.Phone);
            if (phone is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["phone"] = ["Enter a 10-digit mobile number."] });
            var c = await db.Customers.SingleOrDefaultAsync(x => x.CountryCode == cc && x.Phone == phone);
            var name = string.IsNullOrWhiteSpace(req.Name) ? null : req.Name.Trim()[..Math.Min(req.Name.Trim().Length, 60)];
            if (c is null)
            {
                c = new Customer { CountryCode = cc, Phone = phone, Name = name, CreatedAt = clock.GetUtcNow() };
                db.Customers.Add(c);
            }
            else if (c.Name is null && name is not null) c.Name = name;
            await db.SaveChangesAsync();
            return Results.Ok(await CardAsync(db, settings, outletId, c));
        });

        g.MapGet("/guests/{customerId:int}", async (int outletId, int customerId, AppDb db, Settings settings) =>
            await GuestAsync(db, outletId, customerId) is { } c ? Results.Ok(await CardAsync(db, settings, outletId, c)) : Results.NotFound());

        g.MapPut("/guests/{customerId:int}", async (int outletId, int customerId, SaveGuest req, AppDb db, Settings settings) =>
        {
            var c = await GuestAsync(db, outletId, customerId);
            if (c is null) return Results.NotFound();
            var allergies = Allergens.Join(req.Allergies, out var unknown);
            if (unknown.Length > 0)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["allergies"] = [$"Not on the list: {string.Join(", ", unknown)}."] });
            if (req.Preferences?.Trim().Length > 200 || req.Note?.Trim().Length > 300)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["note"] = ["Keep likes to 200 and the note to 300 characters."] });
            static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
            if (Clean(req.Name) is { } n) c.Name = n[..Math.Min(n.Length, 60)];
            (c.Allergies, c.Preferences, c.Vip, c.GuestNote) = (allergies, Clean(req.Preferences), req.Vip, Clean(req.Note));
            await db.SaveChangesAsync();
            return Results.Ok(await CardAsync(db, settings, outletId, c));
        });

        g.MapPut("/tabs/{tabId:int}/guest", async (int outletId, int tabId, SetTabGuest req, AppDb db) =>
        {
            var tab = await db.Tabs.SingleOrDefaultAsync(x => x.Id == tabId && x.OutletId == outletId);
            if (tab is null) return Results.NotFound();
            if (tab.Status != TabStatus.Open) return Results.Conflict("This bill is closed.");
            if (req.CustomerId is int cid && await GuestAsync(db, outletId, cid) is null) return Results.NotFound();
            tab.CustomerId = req.CustomerId;
            tab.GuestName = string.IsNullOrWhiteSpace(req.GuestName) ? null : req.GuestName.Trim()[..Math.Min(req.GuestName.Trim().Length, 60)];
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapPost("/concierge", async (int outletId, ConciergeAsk req, AppDb db, Settings settings, TimeProvider clock, IConfiguration config, IHttpClientFactory http,
            ILoggerFactory logs) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var now = clock.GetUtcNow();
            Customer? guest = null;
            TableTab? tab = null;
            if (req.TabId is int tid)
            {
                tab = await db.Tabs.SingleOrDefaultAsync(x => x.Id == tid && x.OutletId == outletId);
                if (tab is null) return Results.NotFound();
            }
            var gid = req.CustomerId ?? tab?.CustomerId;
            if (gid is int g2 && (guest = await GuestAsync(db, outletId, g2)) is null) return Results.NotFound();

            var menu = await OutletMenuAsync(db, o);
            var since = now.AddDays(-28);
            var sold = await (from l in db.OrderLines join x in db.Orders on l.OrderId equals x.Id
                    where x.OutletId == outletId && x.CreatedAt >= since && x.Kind != OrderKind.TabBill && x.Status != OrderStatus.Cancelled && x.Status != OrderStatus.AwaitingPayment
                    select l)
                .GroupBy(l => l.MenuItemId).Select(x => new { Id = x.Key, Qty = x.Sum(l => l.Quantity) }).ToDictionaryAsync(x => x.Id, x => x.Qty);
            var tabLines = tab is null ? [] : await (from l in db.OrderLines join x in db.Orders on l.OrderId equals x.Id
                where x.TabId == tab.Id && x.Kind == OrderKind.TabRound && x.Status != OrderStatus.Cancelled select l.MenuItemId).ToListAsync();
            var card = guest is null ? null : await CardAsync(db, settings, outletId, guest);
            var waits = await db.WaitList.Where(w => w.OutletId == outletId && w.Status == WaitStatus.Waiting).ToListAsync();
            var slow = await db.Orders.Where(x => x.OutletId == outletId && x.Kind != OrderKind.TabBill && x.CreatedAt >= now.AddHours(-6)
                    && (x.Status == OrderStatus.New || x.Status == OrderStatus.Preparing) && x.CreatedAt <= now.AddMinutes(-20))
                .OrderBy(x => x.CreatedAt).Take(3).Select(x => new { x.Number, x.TableName, x.CreatedAt }).ToListAsync();

            var tips = Advise(o, card, menu, sold, tabLines, waits, now, slow.Select(s => (s.Number, s.TableName, Mins(s.CreatedAt, now))).ToList());
            var answer = AnswerByRules(req.Question, menu, card);
            var source = "rules";
            if (!string.IsNullOrWhiteSpace(req.Question) || card is not null)
            {
                var ai = await AskOllamaAsync(config, http, logs, o, card, menu, tips, req.Question);
                if (ai is not null) (answer, source) = (ai, "ai");
            }
            return Results.Ok(new ConciergeReply(source, tips, answer));
        });
    }

    static async Task<Customer?> GuestAsync(AppDb db, int outletId, int customerId)
    {
        var cc = await db.Outlets.Where(x => x.Id == outletId).Select(x => x.CountryCode).SingleOrDefaultAsync();
        return await db.Customers.SingleOrDefaultAsync(x => x.Id == customerId && x.CountryCode == cc);
    }

    /// <summary>A guest's card. Spend and favourites come from this outlet only, so other outlets' history stays with them.</summary>
    public static async Task<GuestCard> CardAsync(AppDb db, Settings settings, int outletId, Customer c)
    {
        var mine = db.Orders.Where(x => x.OutletId == outletId && x.CustomerId == c.Id && x.Kind != OrderKind.TabRound
            && x.Status != OrderStatus.Cancelled && x.Status != OrderStatus.AwaitingPayment);
        var orders = await mine.CountAsync();
        var spent = await mine.SumAsync(x => (decimal?)x.Total) ?? 0;
        var favs = (await (from l in db.OrderLines join x in mine on l.OrderId equals x.Id where l.Name != DeliveryCharge.Name select l)
                .GroupBy(l => l.MenuItemId).Select(x => new { Id = x.Key, Name = x.Max(l => l.Name), Times = x.Sum(l => l.Quantity) })
                .OrderByDescending(x => x.Times).Take(5).ToListAsync())
            .Select(x => new FavouriteDish(x.Id, x.Name, x.Times)).ToList();
        var dto = Loyalty.ToDto(c, settings);
        return new GuestCard(c.Id, c.Name ?? "Member " + c.Phone[^4..], c.Phone, Tier(c.Visits), c.Vip, Allergens.Parse(c.Allergies), c.Preferences, c.GuestNote,
            c.Visits, c.Points, dto.PointsValue, dto.CanRedeem, spent, orders, c.LastVisitAt, favs, c.MarketingOptIn);
    }

    public record Dish(int Id, string Name, string Category, decimal Price, string[] Allergens, string? Diet, int? Spice);

    static async Task<List<Dish>> OutletMenuAsync(AppDb db, Outlet o)
    {
        var off = await db.MenuExclusions.Where(x => x.OutletId == o.Id).Select(x => x.MenuItemId).ToListAsync();
        var items = await db.MenuItems.Where(m => m.Active && !off.Contains(m.Id))
            .Select(m => new { m.Id, m.Name, m.Category, m.Allergens, m.Diet, m.Spice, Price = m.Prices.Where(p => p.CountryCode == o.CountryCode).Select(p => (decimal?)p.Price).FirstOrDefault() })
            .ToListAsync();
        return items.Where(m => m.Price != null).Select(m => new Dish(m.Id, m.Name, m.Category, m.Price!.Value, Allergens.Parse(m.Allergens), m.Diet, m.Spice)).ToList();
    }

    static bool Drink(string category) =>
        new[] { "drink", "beverage", "tea", "coffee", "lassi", "juice", "shake" }.Any(w => category.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>Wants only vegan or vegetarian food, going by the likes staff wrote down.</summary>
    static string? DietFrom(string? prefs) =>
        prefs is null ? null : prefs.Contains("vegan", StringComparison.OrdinalIgnoreCase) ? "Vegan"
        : prefs.Contains("veg", StringComparison.OrdinalIgnoreCase) && !prefs.Contains("non-veg", StringComparison.OrdinalIgnoreCase)
          && !prefs.Contains("non veg", StringComparison.OrdinalIgnoreCase) ? "Vegetarian" : null;

    static bool Suits(Dish d, string? diet) => diet switch
    {
        "Vegan" => d.Diet == "Vegan",
        "Vegetarian" => d.Diet is "Vegan" or "Vegetarian",
        _ => true,
    };

    /// <summary>The concierge's rules. Pure, so it can be tested without a database.</summary>
    public static List<ConciergeTip> Advise(Outlet o, GuestCard? g, List<Dish> menu, Dictionary<int, int> sold, List<int> onTab, List<WaitEntry> waits,
        DateTimeOffset now, List<(int Number, string? Table, int Minutes)> slow)
    {
        var tips = new List<ConciergeTip>();
        var allergies = g?.Allergies ?? [];
        var diet = DietFrom(g?.Preferences);
        var safe = menu.Where(d => !d.Allergens.Intersect(allergies).Any() && Suits(d, diet) && !Drink(d.Category)).ToList();
        if (g is not null)
        {
            if (g.Vip) tips.Add(new("vip", "VIP guest", $"Greet {g.Name} by name and ask the manager to stop by the table.", []));
            if (allergies.Length > 0)
            {
                var risky = menu.Where(d => d.Allergens.Intersect(allergies).Any()).ToList();
                var favRisk = risky.Where(d => g.Favourites.Any(f => f.MenuItemId == d.Id)).Select(d => d.Name).ToList();
                tips.Add(new("allergy", $"Allergy guard: {string.Join(", ", allergies)}",
                    $"{safe.Count} dishes are safe and {risky.Count} contain {string.Join(" or ", allergies).ToLowerInvariant()}. " +
                    (favRisk.Count > 0 ? $"Careful: {string.Join(", ", favRisk)} is one of their usuals and isn't safe. " : "") +
                    "Write the allergy in the kitchen note.", risky.Select(d => d.Id).ToArray()));
            }
            var picks = g.Favourites.Select(f => safe.FirstOrDefault(d => d.Id == f.MenuItemId)).OfType<Dish>()
                .Concat(safe.OrderByDescending(d => sold.GetValueOrDefault(d.Id)))
                .Where(d => !onTab.Contains(d.Id)).DistinctBy(d => d.Id).Take(3).ToList();
            if (picks.Count > 0)
                tips.Add(new("pick", g.Favourites.Count > 0 ? "Their usual, made safe" : "Safe picks to suggest",
                    $"Suggest {string.Join(", ", picks.Select(d => d.Name))}" + (diet is not null ? $" ({diet.ToLowerInvariant()})." : "."), picks.Select(d => d.Id).ToArray()));
            var next = g.Visits + 1;
            if (Milestones.Contains(next))
                tips.Add(new("milestone", $"Visit number {next}", $"This is {g.Name}'s visit {next}. Thank them, and a small dessert on the house goes a long way.", []));
            var tierNext = Tier(next);
            if (tierNext != g.Tier && !Milestones.Contains(next))
                tips.Add(new("milestone", $"Becomes {tierNext} today", $"{g.Name} reaches {tierNext} with this visit. Tell them.", []));
            if (g.CanRedeem)
                tips.Add(new("points", "Points to spend", $"{g.Points} points, worth {g.PointsValue:0.##} off. Offer to use them on the bill.", []));
        }
        else
        {
            var best = menu.Where(d => !Drink(d.Category) && !onTab.Contains(d.Id)).OrderByDescending(d => sold.GetValueOrDefault(d.Id)).Take(3).ToList();
            if (best.Count > 0)
                tips.Add(new("pick", "Best sellers this month", $"Suggest {string.Join(", ", best.Select(d => d.Name))}.", best.Select(d => d.Id).ToArray()));
        }
        if (onTab.Count > 0 && !onTab.Any(id => menu.FirstOrDefault(d => d.Id == id) is { } d && Drink(d.Category)))
        {
            var drink = menu.Where(d => Drink(d.Category) && !d.Allergens.Intersect(allergies).Any()).OrderByDescending(d => sold.GetValueOrDefault(d.Id)).FirstOrDefault();
            if (drink is not null) tips.Add(new("pairing", "Nothing to drink yet", $"Offer {drink.Name} with the food.", [drink.Id]));
        }
        foreach (var w in waits.Where(w => (now - w.AddedAt).TotalMinutes > w.QuoteMinutes).OrderBy(w => w.AddedAt).Take(3))
        {
            var waited = Mins(w.AddedAt, now);
            var text = $"Sorry for the wait, {w.Name}. Your table at Nepali Grains {o.Name} is nearly ready, and there's a free tea for you when you sit down.";
            tips.Add(new("wait", $"{w.Name} has waited {waited} min", $"Quoted {w.QuoteMinutes} min for {w.PartySize}. Say sorry and offer a free tea or a starter.", [],
                WhatsAppLink(o.CountryCode, w.Phone, text)));
        }
        foreach (var s in slow)
            tips.Add(new("kitchen", $"Order #{s.Number} is slow", $"{(s.Table is null ? "It" : s.Table)} has waited {s.Minutes} min. Check with the pass and keep the guests updated.", []));
        return tips;
    }

    /// <summary>A free WhatsApp click-to-chat link (no paid API): staff tap it and send from their own WhatsApp.</summary>
    public static string? WhatsAppLink(string countryCode, string? phone, string text) =>
        string.IsNullOrWhiteSpace(phone) ? null : $"https://wa.me/{(countryCode == "NP" ? "977" : "91")}{phone}?text={Uri.EscapeDataString(text)}";

    /// <summary>Answers simple questions without AI: which dishes are safe for an allergen or a diet.</summary>
    public static string? AnswerByRules(string? question, List<Dish> menu, GuestCard? g)
    {
        if (string.IsNullOrWhiteSpace(question)) return null;
        var q = question.ToLowerInvariant();
        var named = Allergens.All.Where(a => q.Contains(a.ToLowerInvariant()) || (a == "Dairy" && (q.Contains("milk") || q.Contains("lactose")))
            || (a == "Nuts" && q.Contains("nut")) || (a == "Gluten" && (q.Contains("wheat") || q.Contains("celiac") || q.Contains("coeliac")))).ToList();
        var diet = q.Contains("vegan") ? "Vegan" : q.Contains("veg") ? "Vegetarian" : null;
        var avoid = named.Concat(g?.Allergies ?? []).Distinct().ToList();
        if (avoid.Count == 0 && diet is null)
            return "I can answer which dishes are safe for an allergy or a diet (for example \"what is gluten free?\"). Longer answers need the free local AI (Ollama) set up on the server.";
        var ok = menu.Where(d => !d.Allergens.Intersect(avoid).Any() && Suits(d, diet)).OrderBy(d => d.Category).ThenBy(d => d.Name).ToList();
        var label = string.Join(" and ", avoid.Select(a => $"{a.ToLowerInvariant()}-free").Concat(diet is null ? [] : [diet.ToLowerInvariant()]));
        if (ok.Count == 0) return $"No dish on today's menu is {label}.";
        return $"{ok.Count} dishes are {label}: {string.Join(", ", ok.Take(12).Select(d => d.Name))}{(ok.Count > 12 ? " and more" : "")}. " +
            "Dishes without allergen tags count as safe, so check new dishes with the kitchen.";
    }

    sealed record OllamaReply([property: JsonPropertyName("response")] string? Response);

    /// <summary>Asks a local Ollama model (free and open source) when one is set up. Any failure falls back to the rules quietly.</summary>
    static async Task<string?> AskOllamaAsync(IConfiguration config, IHttpClientFactory http, ILoggerFactory logs, Outlet o, GuestCard? g, List<Dish> menu,
        List<ConciergeTip> tips, string? question)
    {
        var url = config["Ai:OllamaUrl"];
        var model = config["Ai:Model"];
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(model)) return null;
        var p = new StringBuilder();
        p.AppendLine($"You help front-of-house staff at Nepali Grains {o.Name}, a restaurant. Answer in at most 4 short sentences. Never call a dish safe if its allergens clash.");
        if (g is not null)
            p.AppendLine($"Guest: {g.Name}, {g.Tier}, {g.Visits} visits{(g.Vip ? ", VIP" : "")}. Allergies: {(g.Allergies.Length == 0 ? "none" : string.Join(", ", g.Allergies))}. " +
                $"Likes: {g.Preferences ?? "unknown"}. Usuals: {string.Join(", ", g.Favourites.Select(f => f.Name))}.");
        p.AppendLine("Menu (name | category | allergens | diet | spice 0-3):");
        foreach (var d in menu.Take(80)) p.AppendLine($"{d.Name} | {d.Category} | {string.Join("/", d.Allergens)} | {d.Diet ?? "-"} | {d.Spice?.ToString() ?? "-"}");
        p.AppendLine("Notes so far: " + string.Join(" ", tips.Select(t => t.Title + ": " + t.Text)));
        p.AppendLine(string.IsNullOrWhiteSpace(question) ? "Give the staff member your best advice for this guest." : "Question: " + question.Trim());
        try
        {
            var client = http.CreateClient("ollama");
            client.Timeout = TimeSpan.FromSeconds(20);
            var res = await client.PostAsJsonAsync(url.TrimEnd('/') + "/api/generate", new { model, prompt = p.ToString(), stream = false });
            if (!res.IsSuccessStatusCode) return null;
            var body = await res.Content.ReadFromJsonAsync<OllamaReply>();
            return string.IsNullOrWhiteSpace(body?.Response) ? null : body.Response.Trim();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            logs.CreateLogger("Concierge").LogWarning("Ollama didn't answer: {Message}", e.Message);
            return null;
        }
    }
}
