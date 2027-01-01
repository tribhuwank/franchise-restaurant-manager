using System.Text.RegularExpressions;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Hotel;

public record HotelSettings(bool On, string CheckIn, string CheckOut, bool Consent, bool Only = false);
public record SaveRoomType(string Name, int Sleeps, decimal Rate, string? Note = null, bool Active = true);
public record SaveRoom(string Name, int TypeId, string? Floor = null, bool Active = true);
public record SetRoomState(RoomState State, string? Note = null);
public record RoomTypeDto(int Id, string Name, int Sleeps, decimal Rate, string? Note, bool Active, int Rooms);
/// <param name="Stay">Who is in the room now.</param>
/// <param name="NextArrive">When the next party this room is kept for arrives.</param>
public record RoomDto(int Id, string Name, int TypeId, string TypeName, string? Floor, RoomState State, string? StateNote, bool Active, StayRow? Stay, DateOnly? NextArrive);
public record HotelBoard(HotelSettings Settings, bool Supported, DateOnly Today, string Currency, IReadOnlyList<RoomTypeDto> Types, IReadOnlyList<RoomDto> Rooms,
    IReadOnlyList<StayRow> Arrivals, IReadOnlyList<StayRow> Leaving, int InHouse, int Guests, int Free, int ToClean, int FnmisWaiting, IReadOnlyList<string> PaymentMethods,
    /// <summary>Asked for on the website and not answered yet.</summary>
    int Requests = 0);
public record HotelCalendar(DateOnly From, int Days, IReadOnlyList<RoomDto> Rooms, IReadOnlyList<StayRow> Stays);
public record Vacancy(int TypeId, string Name, int Sleeps, decimal Rate, int Free, IReadOnlyList<int> RoomIds);
public record HotelNight(DateOnly Date, int Sold, int Rooms, decimal Revenue);
/// <param name="AverageRate">Room income (before VAT) for each night sold.</param>
/// <param name="PerRoom">Room income (before VAT) for each room the hotel has, sold or not.</param>
public record HotelReport(string Currency, IReadOnlyList<HotelNight> Nights, decimal Occupancy, decimal AverageRate, decimal PerRoom, decimal Revenue, decimal FoodToRooms,
    /// <summary>Trips, events, services and other extras, VAT included.</summary>
    decimal Services = 0);

/// <summary>Rooms, their types and prices, housekeeping, and what is free when.</summary>
public static partial class Rooms
{
    [GeneratedRegex("^([01][0-9]|2[0-3]):[0-5][0-9]$")] private static partial Regex Clock();

    /// <summary>Hotel bills follow Nepal's rules only so far. India taxes rooms at other rates than food, which isn't built.</summary>
    public static bool Supported(Outlet o) => o.CountryCode == "NP";

    public static HotelSettings SettingsOf(Outlet o) => new(o.Hotel && Parts.Has(Part.Hotel), o.HotelCheckIn ?? "14:00", o.HotelCheckOut ?? "12:00", o.HotelConsent, o.HotelOnly && Parts.Has(Part.Hotel));

    internal static IResult Bad(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["hotel"] = [message] }, detail: message);
    internal static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];

    /// <summary>One change to the hotel's bookings at a time, so the last room can't be sold twice. Call inside a transaction.</summary>
    internal static Task LockAsync(AppDb db, int outletId) => db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(8, {outletId})");

    /// <summary>The morning a stay frees its room. A guest who should have left before today is still there tonight.</summary>
    public static DateOnly Until(Stay s, DateOnly today) => s.Status == StayStatus.InHouse && s.Depart < today ? today.AddDays(1) : s.Depart;

    /// <summary>Stays that hold a room on at least one night of [from, to).</summary>
    public static async Task<List<Stay>> HoldingAsync(AppDb db, int outletId, DateOnly from, DateOnly to, DateOnly today, int? except = null) =>
        (await db.Stays.Where(s => s.OutletId == outletId && !s.Visit && s.Id != except && (s.Status == StayStatus.Booked && s.Depart > from || s.Status == StayStatus.InHouse) && s.Arrive < to).ToListAsync())
            .Where(s => Until(s, today) > from).ToList();

    /// <summary>How many rooms of each type are free on every night of [from, to), and which ones.</summary>
    public static async Task<List<Vacancy>> FreeAsync(AppDb db, int outletId, DateOnly from, DateOnly to, DateOnly today, int? except = null)
    {
        var types = await db.RoomTypes.Where(t => t.OutletId == outletId && t.Active).OrderBy(t => t.Rate).ToListAsync();
        var rooms = await db.Rooms.Where(r => r.OutletId == outletId && r.Active).OrderBy(r => r.Name).ToListAsync();
        var held = await HoldingAsync(db, outletId, from, to, today, except);
        // A guest moved to a better room takes that room, not one of the type they booked.
        int? Takes(Stay s) => rooms.FirstOrDefault(r => r.Id == s.RoomId)?.TypeId ?? s.TypeId;
        return types.Select(t =>
        {
            var mine = rooms.Where(r => r.TypeId == t.Id && r.State != RoomState.OutOfOrder).ToList();
            var busiest = 0;
            for (var d = from; d < to; d = d.AddDays(1)) busiest = Math.Max(busiest, held.Count(s => Takes(s) == t.Id && s.Arrive <= d && Until(s, today) > d));
            return new Vacancy(t.Id, t.Name, t.Sleeps, t.Rate, Math.Max(0, mine.Count - busiest), mine.Where(r => held.All(s => s.RoomId != r.Id)).Select(r => r.Id).ToList());
        }).ToList();
    }

    static async Task<List<RoomDto>> ListAsync(AppDb db, int outletId, DateOnly today, bool all)
    {
        var types = await db.RoomTypes.Where(t => t.OutletId == outletId).ToDictionaryAsync(t => t.Id, t => t.Name);
        var rooms = await db.Rooms.Where(r => r.OutletId == outletId && (all || r.Active)).ToListAsync();
        var stays = await db.Stays.Include(s => s.Entries).Where(s => s.OutletId == outletId && s.RoomId != null && (s.Status == StayStatus.InHouse || s.Status == StayStatus.Booked)).ToListAsync();
        var rows = await Stays.RowsAsync(db, stays, today);
        return rooms.OrderBy(r => r.Name.Length).ThenBy(r => r.Name).Select(r => new RoomDto(r.Id, r.Name, r.TypeId, types[r.TypeId], r.Floor, r.State, r.StateNote, r.Active,
            rows.FirstOrDefault(s => s.RoomId == r.Id && s.Status == StayStatus.InHouse),
            rows.Where(s => s.RoomId == r.Id && s.Status == StayStatus.Booked).Select(s => (DateOnly?)s.Arrive).Min())).ToList();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var desk = app.In(Part.Hotel).MapGroup("/api/outlets/{outletId:int}/hotel").WithTags("Hotel").ForOutlet(Roles.HotelRoles);
        var manager = app.In(Part.Hotel).MapGroup("/api/outlets/{outletId:int}/hotel").WithTags("Hotel").ForOutlet(Roles.Manager);

        // Everyone's app asks this to decide whether to show the hotel pages.
        app.MapGet("/api/outlets/{outletId:int}/hotel/settings", async (int outletId, AppDb db) =>
            await db.Outlets.FindAsync(outletId) is { } o ? Results.Ok(SettingsOf(o)) : Results.NotFound()).WithTags("Hotel").ForOutlet(Roles.OutletStaff);

        manager.MapPut("/settings", async (int outletId, HotelSettings req, AppDb db, HttpContext http, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (req.On && !Supported(o)) return Bad("The hotel module works for outlets in Nepal for now. India taxes rooms at different rates from food, and that isn't built yet.");
            if (!Clock().IsMatch(req.CheckIn ?? "") || !Clock().IsMatch(req.CheckOut ?? "")) return Bad("Enter the times like 14:00.");
            if (!req.On && await db.Stays.AnyAsync(s => s.OutletId == outletId && (s.Status == StayStatus.InHouse || s.Status == StayStatus.Booked)))
                return Results.Conflict("There are guests or bookings. Check them out or cancel them before switching the hotel off.");
            if (!req.On && await db.HotelBookings.AnyAsync(b => b.OutletId == outletId && (b.Status == HotelBookingStatus.Requested || b.Status == HotelBookingStatus.Confirmed && b.EndAt > clock.GetUtcNow())))
                return Results.Conflict("There are trips, events or services booked, or requests waiting. Finish or cancel them before switching the hotel off.");
            if (!req.On) o.HotelOnline = false;
            var only = req.On && req.Only;
            if (only && !o.HotelOnly)
            {
                if (await Pos.UnfinishedAsync(db, outletId, clock.GetUtcNow()) is { } unfinished) return Results.Conflict(unfinished);
                // Nobody would see what customers send in, so stop taking it.
                o.HotelOnlyStopped = (o.OnlineOrdering ? CustomerOrders.Online : 0) | (o.QrOrdering ? CustomerOrders.TableQr : 0) | (o.Bookings ? CustomerOrders.TableBookings : 0);
                (o.OnlineOrdering, o.QrOrdering, o.Bookings) = (false, false, false);
            }
            else if (!only && o.HotelOnly)
            {
                o.OnlineOrdering |= o.HotelOnlyStopped.HasFlag(CustomerOrders.Online);
                o.QrOrdering |= o.HotelOnlyStopped.HasFlag(CustomerOrders.TableQr);
                o.Bookings |= o.HotelOnlyStopped.HasFlag(CustomerOrders.TableBookings);
                o.HotelOnlyStopped = CustomerOrders.None;
            }
            o.HotelOnly = only;
            http.AuditNote($"hotel {(req.On ? "on" : "off")}, consent form {(req.Consent ? "required" : "not required")}{(only ? ", restaurant pages hidden" : "")}");
            (o.Hotel, o.HotelCheckIn, o.HotelCheckOut, o.HotelConsent) = (req.On, req.CheckIn, req.CheckOut, req.Consent);
            await db.SaveChangesAsync();
            return Results.Ok(SettingsOf(o));
        });

        desk.MapGet("/", async (int outletId, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var today = Pos.Today(c, clock.GetUtcNow());
            var rooms = await ListAsync(db, outletId, today, all: true);
            var types = await db.RoomTypes.Where(t => t.OutletId == outletId).OrderBy(t => t.Rate).ThenBy(t => t.Name).ToListAsync();
            var arrivals = await db.Stays.Include(s => s.Entries).Where(s => s.OutletId == outletId && !s.Visit && s.Status == StayStatus.Booked && s.Arrive <= today).OrderBy(s => s.Arrive).ThenBy(s => s.Id).ToListAsync();
            var staying = rooms.Where(r => r.Stay is not null).Select(r => r.Stay!).ToList();
            var free = await FreeAsync(db, outletId, today, today.AddDays(1), today);
            var waiting = await db.StayGuests.CountAsync(g => g.OutletId == outletId && g.Nationality != "NP" && g.FnmisAt == null && g.ErasedAt == null
                && db.Stays.Any(s => s.Id == g.StayId && s.CheckedInAt != null));
            return Results.Ok(new HotelBoard(SettingsOf(o), Supported(o), today, c.Currency,
                types.Select(t => new RoomTypeDto(t.Id, t.Name, t.Sleeps, t.Rate, t.Note, t.Active, rooms.Count(r => r.TypeId == t.Id && r.Active))).ToList(), rooms,
                await Stays.RowsAsync(db, arrivals, today), staying.Where(s => s.Depart <= today).OrderBy(s => s.Depart).ToList(), staying.Count, staying.Sum(s => s.Adults + s.Children),
                free.Sum(f => f.Free), rooms.Count(r => r.Active && r.State == RoomState.Dirty), waiting, Stays.PaymentMethods(c),
                await db.HotelBookings.CountAsync(b => b.OutletId == outletId && b.Status == HotelBookingStatus.Requested)));
        });

        desk.MapGet("/free", async (int outletId, DateOnly from, DateOnly to, int? stayId, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (to <= from || to.DayNumber - from.DayNumber > Stays.MaxNights) return Bad($"Pick 1 to {Stays.MaxNights} nights.");
            return Results.Ok(await FreeAsync(db, outletId, from, to, Pos.Today(Countries.Get(o.CountryCode), clock.GetUtcNow()), stayId));
        });

        desk.MapGet("/calendar", async (int outletId, DateOnly? from, int? days, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var today = Pos.Today(Countries.Get(o.CountryCode), clock.GetUtcNow());
            var (f, n) = (from ?? today, Math.Clamp(days ?? 14, 1, 60));
            var end = f.AddDays(n);
            var stays = await db.Stays.Include(s => s.Entries).Where(s => s.OutletId == outletId && !s.Visit && s.Arrive < end && s.Status != StayStatus.Cancelled && s.Status != StayStatus.NoShow
                && (s.Depart > f || s.Status == StayStatus.InHouse)).OrderBy(s => s.Arrive).ToListAsync();
            return Results.Ok(new HotelCalendar(f, n, await ListAsync(db, outletId, today, all: false), await Stays.RowsAsync(db, stays, today)));
        });

        desk.MapPut("/rooms/{roomId:int}/state", async (int outletId, int roomId, SetRoomState req, AppDb db, HttpContext http, TimeProvider clock) =>
        {
            var r = await db.Rooms.SingleOrDefaultAsync(x => x.Id == roomId && x.OutletId == outletId);
            if (r is null || !Enum.IsDefined(req.State)) return Results.NotFound();
            if ((req.State == RoomState.OutOfOrder || r.State == RoomState.OutOfOrder) && req.State != r.State && !http.User.CanUseOutlet(outletId, Roles.Manager)) return Results.Forbid();
            if (req.State == RoomState.OutOfOrder && await db.Stays.AnyAsync(s => s.RoomId == roomId && s.Status == StayStatus.InHouse)) return Results.Conflict($"There are guests in {r.Name}. Move them first.");
            http.AuditNote($"room {r.Name}: {r.State} to {req.State}");
            (r.State, r.StateNote, r.StateAt) = (req.State, Clean(req.Note, 200), clock.GetUtcNow());
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        static string? Problem(SaveRoomType r) => string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 40 ? "Give the room type a name of up to 40 characters."
            : r.Sleeps is < 1 or > 20 ? "Enter how many people it sleeps, 1 to 20." : r.Rate is <= 0 or > 1_000_000 ? "Enter the price for a night, VAT included." : null;

        manager.MapPost("/types", async (int outletId, SaveRoomType req, AppDb db) =>
        {
            if (Problem(req) is { } error) return Bad(error);
            var name = req.Name.Trim();
            if (await db.RoomTypes.AnyAsync(t => t.OutletId == outletId && t.Name == name)) return Results.Conflict($"There is already a room type {name}.");
            var t = new RoomType { OutletId = outletId, Name = name, Sleeps = req.Sleeps, Rate = Math.Round(req.Rate, 2), Note = Clean(req.Note, 200), Active = req.Active };
            db.RoomTypes.Add(t);
            await db.SaveChangesAsync();
            return Results.Created($"/api/outlets/{outletId}/hotel/types/{t.Id}", new RoomTypeDto(t.Id, t.Name, t.Sleeps, t.Rate, t.Note, t.Active, 0));
        });

        manager.MapPut("/types/{typeId:int}", async (int outletId, int typeId, SaveRoomType req, AppDb db, HttpContext http) =>
        {
            var t = await db.RoomTypes.SingleOrDefaultAsync(x => x.Id == typeId && x.OutletId == outletId);
            if (t is null) return Results.NotFound();
            if (Problem(req) is { } error) return Bad(error);
            var name = req.Name.Trim();
            if (await db.RoomTypes.AnyAsync(x => x.OutletId == outletId && x.Name == name && x.Id != typeId)) return Results.Conflict($"There is already a room type {name}.");
            if (t.Rate != req.Rate) http.AuditNote($"{t.Name}: {t.Rate} to {req.Rate} a night");
            (t.Name, t.Sleeps, t.Rate, t.Note, t.Active) = (name, req.Sleeps, Math.Round(req.Rate, 2), Clean(req.Note, 200), req.Active);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        async Task<IResult?> CheckAsync(AppDb db, int outletId, SaveRoom r, int? self)
        {
            if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 12) return Bad("Give the room a number or name of up to 12 characters.");
            if (!await db.RoomTypes.AnyAsync(t => t.Id == r.TypeId && t.OutletId == outletId)) return Bad("Pick the room's type.");
            var name = r.Name.Trim();
            return await db.Rooms.AnyAsync(x => x.OutletId == outletId && x.Name == name && x.Id != self) ? Results.Conflict($"There is already a room {name}.") : null;
        }

        manager.MapPost("/rooms", async (int outletId, SaveRoom req, AppDb db) =>
        {
            if (await CheckAsync(db, outletId, req, null) is { } error) return error;
            var r = new Room { OutletId = outletId, Name = req.Name.Trim(), TypeId = req.TypeId, Floor = Clean(req.Floor, 20), Active = req.Active };
            db.Rooms.Add(r);
            await db.SaveChangesAsync();
            return Results.Created($"/api/outlets/{outletId}/hotel/rooms/{r.Id}", new { r.Id });
        });

        manager.MapPut("/rooms/{roomId:int}", async (int outletId, int roomId, SaveRoom req, AppDb db) =>
        {
            var r = await db.Rooms.SingleOrDefaultAsync(x => x.Id == roomId && x.OutletId == outletId);
            if (r is null) return Results.NotFound();
            if (await CheckAsync(db, outletId, req, roomId) is { } error) return error;
            if (!req.Active && await db.Stays.AnyAsync(s => s.RoomId == roomId && (s.Status == StayStatus.InHouse || s.Status == StayStatus.Booked)))
                return Results.Conflict($"{r.Name} has guests or a booking. Move them first.");
            (r.Name, r.TypeId, r.Floor, r.Active) = (req.Name.Trim(), req.TypeId, Clean(req.Floor, 20), req.Active);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        manager.MapGet("/report", async (int outletId, int? days, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var today = Pos.Today(c, clock.GetUtcNow());
            var from = today.AddDays(-Math.Clamp(days ?? 30, 1, 366));
            var rooms = await db.Rooms.CountAsync(r => r.OutletId == outletId && r.Active);
            // Nights slept, up to last night. A guest who came and left the same day paid for one night.
            var stays = await db.Stays.Where(s => s.OutletId == outletId && !s.Visit && (s.Status == StayStatus.InHouse || s.Status == StayStatus.CheckedOut) && s.Arrive < today).ToListAsync();
            var nights = Enumerable.Range(0, today.DayNumber - from.DayNumber).Select(i => from.AddDays(i)).Select(d =>
            {
                var sold = stays.Where(s => s.Arrive <= d && (s.Status == StayStatus.InHouse || s.Depart > d || s.Arrive == s.Depart && s.Arrive == d)).ToList();
                return new HotelNight(d, sold.Count, rooms, sold.Sum(s => Billing.Calculate(c, s.Rate).Subtotal));
            }).ToList();
            var (sold, revenue) = (nights.Sum(n => n.Sold), nights.Sum(n => n.Revenue));
            var start = Pos.DayBounds(c, from).Start;
            var food = await db.StayEntries.Where(e => e.OutletId == outletId && e.At >= start && (e.Kind == StayEntryKind.Food || e.Kind == StayEntryKind.FoodRefund)).SumAsync(e => (decimal?)e.Amount) ?? 0;
            var services = await db.StayEntries.Where(e => e.OutletId == outletId && e.At >= start && e.Kind == StayEntryKind.Extra).SumAsync(e => (decimal?)e.Amount) ?? 0;
            var available = rooms * nights.Count;
            return Results.Ok(new HotelReport(c.Currency, nights, available == 0 ? 0 : Math.Round((decimal)sold / available, 3), sold == 0 ? 0 : Math.Round(revenue / sold, 2),
                available == 0 ? 0 : Math.Round(revenue / available, 2), revenue, food, services));
        });
    }
}
