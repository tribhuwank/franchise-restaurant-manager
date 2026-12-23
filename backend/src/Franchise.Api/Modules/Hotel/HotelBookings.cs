using System.Globalization;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Modules.Platform;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Hotel;

/// <param name="Date">Local day and time, like "06:00".</param>
/// <param name="Price">For one person, booking or hour, when it isn't the usual price. Only a manager can go below that.</param>
/// <param name="StayId">The guest's open bill it goes on. Without one it gets a bill of its own.</param>
public record SaveHotelBooking(int ServiceId, DateOnly Date, string Time, int People, string Name, string? Phone = null, string? Email = null, int? Hours = null, decimal? Price = null,
    string? Note = null, int? StayId = null);
public record ConfirmHotelBooking(int? StayId = null);
public record DeclineHotelBooking(string Reason);
/// <param name="Reason">The guest sees this.</param>
/// <param name="KeepCharge">Leave the price on their bill, for somebody who didn't come or cancelled too late.</param>
public record CancelHotelBooking(string Reason, bool NoShow = false, bool KeepCharge = false);

/// <param name="What">The service, or the type of room.</param>
/// <param name="Bill">Whose bill it's on, in words.</param>
/// <param name="Due">What is left to pay on that whole bill.</param>
public record HotelBookingRow(int Id, HotelBookingStatus Status, int? ServiceId, ServiceKind? Kind, string What, DateOnly Date, string Time, DateOnly EndDate, string EndTime, int? Nights,
    string Name, string? Phone, string? Email, int People, int Children, int? Hours, decimal UnitPrice, decimal Amount, string Currency, string? Note, string? Reason, bool Web, DateTimeOffset CreatedAt,
    int? StayId, string? Bill, bool BillOpen, decimal? Due, string? Partner, string? LicenceNo, string Link);
public record HotelDiary(DateOnly Today, DateOnly From, int Days, string Currency, bool Online, IReadOnlyList<HotelBookingRow> Requests, IReadOnlyList<HotelBookingRow> Bookings,
    IReadOnlyList<ServiceDto> Services);

/// <summary>
/// Services booked for guests, and what guests ask for on the website. A confirmed service is an extra on the guest's open bill, or on a bill of its
/// own (a <see cref="Stay"/> without a room), so payments, tax invoices, refunds and the accounts work as they do for rooms.
/// </summary>
public static class HotelBookings
{
    static IResult Bad(string message) => Rooms.Bad(message);
    static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    internal static DateTimeOffset At(Outlet o, DateOnly day, string time)
    {
        var local = day.ToDateTime(TimeOnly.ParseExact(time, "HH:mm", CultureInfo.InvariantCulture));
        return new DateTimeOffset(local, Bookings.Zone(o).GetUtcOffset(local)).ToUniversalTime();
    }
    static DateTime Local(Outlet o, DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, Bookings.Zone(o)).DateTime;
    static string Clock(DateTime t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);
    internal static string Link(IConfiguration cfg, string code) => $"{Hosting.CurrentRestaurant.SiteUrl(cfg)}/hotel/booking/{code}";

    static int Quantity(HotelService s, int people, int? hours) => s.Per switch { ServicePer.Person => people, ServicePer.Hour => hours ?? 1, _ => 1 };

    /// <summary>Checks what guests and staff both fill in.</summary>
    internal static string? Problem(HotelService s, SaveHotelBooking r, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 80) return "Enter the guest's name, up to 80 characters.";
        if (!string.IsNullOrWhiteSpace(r.Phone) && !Stays.PhonePattern().IsMatch(r.Phone.Trim())) return "Check the phone number.";
        if (!string.IsNullOrWhiteSpace(r.Email) && (r.Email.Trim().Length > 120 || !r.Email.Contains('@'))) return "Check the email address.";
        if (!HotelServices.Clock().IsMatch(r.Time ?? "")) return "Enter the time like 14:00.";
        if (r.Date > today.AddDays(730)) return "Bookings can be up to two years ahead.";
        if (r.People < 1 || r.People > (s.Capacity ?? 5000)) return s.Capacity is int max ? $"{s.Name} takes up to {max} people." : "Enter how many people.";
        if (s.Per == ServicePer.Hour && r.Hours is null or < 1 or > 72) return "Enter how many hours, 1 to 72.";
        if (r.Price is < 0 or > 1_000_000) return "Check the price.";
        return null;
    }

    internal static (DateTimeOffset Start, DateTimeOffset End) Span(Outlet o, HotelService s, SaveHotelBooking r)
    {
        var start = At(o, r.Date, r.Time);
        return (start, start.AddMinutes(s.Per == ServicePer.Hour ? r.Hours!.Value * 60 : s.Minutes));
    }

    /// <summary>Whether there is still place. Requests don't count, only what the front desk confirmed. To hold the place, call after <see cref="Rooms.LockAsync"/>.</summary>
    internal static async Task<string?> FullAsync(AppDb db, HotelService s, DateTimeOffset start, DateTimeOffset end, int people, int? except = null)
    {
        if (s.Capacity is null && !s.Exclusive) return null;
        var others = await db.HotelBookings.Where(b => b.ServiceId == s.Id && b.Id != except && b.Status == HotelBookingStatus.Confirmed && b.StartAt < end && b.EndAt > start)
            .Select(b => new { b.StartAt, b.EndAt, b.People }).ToListAsync();
        if (others.Count == 0) return null;
        if (s.Exclusive) return $"{s.Name} is already booked at that time.";
        // The number of people only goes up when somebody starts, so those moments are enough.
        var busiest = others.Select(b => b.StartAt).Append(start).Where(t => t >= start).Max(t => others.Where(b => b.StartAt <= t && b.EndAt > t).Sum(b => b.People));
        return busiest + people <= s.Capacity ? null : busiest >= s.Capacity ? $"{s.Name} is full at that time." : $"Only {s.Capacity - busiest} places are left for {s.Name} at that time.";
    }

    static async Task<List<HotelBookingRow>> RowsAsync(AppDb db, Outlet o, IReadOnlyList<HotelBooking> list, DateOnly today, IConfiguration cfg)
    {
        if (list.Count == 0) return [];
        var services = await db.HotelServices.Where(s => s.OutletId == o.Id).ToDictionaryAsync(s => s.Id);
        var types = await db.RoomTypes.Where(t => t.OutletId == o.Id).ToDictionaryAsync(t => t.Id, t => t.Name);
        var stayIds = list.Where(b => b.StayId is not null).Select(b => b.StayId!.Value).Distinct().ToList();
        var stays = (await Stays.RowsAsync(db, await db.Stays.AsNoTracking().Include(s => s.Entries).Where(s => stayIds.Contains(s.Id)).ToListAsync(), today)).ToDictionary(s => s.Id);
        return list.Select(b =>
        {
            var s = b.ServiceId is int sid ? services[sid] : null;
            var stay = b.StayId is int id ? stays[id] : null;
            var (from, to) = (Local(o, b.StartAt), Local(o, b.EndAt));
            return new HotelBookingRow(b.Id, b.Status, b.ServiceId, s?.Kind, s?.Name ?? types[b.TypeId!.Value], DateOnly.FromDateTime(from), Clock(from), DateOnly.FromDateTime(to), Clock(to),
                b.Depart is DateOnly d ? d.DayNumber - b.Arrive!.Value.DayNumber : null, b.Name, b.Phone, b.Email, b.People, b.Children, b.Hours, b.UnitPrice, b.Amount, b.Currency, b.Note, b.Reason,
                b.Web, b.CreatedAt, b.StayId, stay is null ? null : stay.Visit ? "Own bill" : stay.RoomName is null ? $"{stay.TypeName} room, {stay.GuestName}" : $"Room {stay.RoomName}, {stay.GuestName}",
                stay?.Status is StayStatus.Booked or StayStatus.InHouse, stay?.Status is StayStatus.Booked or StayStatus.InHouse ? stay.Due : null, s?.Partner, s?.LicenceNo, Link(cfg, b.Code));
        }).ToList();
    }

    static string LineText(Outlet o, HotelService s, HotelBooking b) => $"{s.Name}, {Local(o, b.StartAt).ToString("d MMM", CultureInfo.InvariantCulture)}";

    /// <summary>Puts a booking on a guest's open bill, or starts one for it. What a partner agency runs is paid to them, so it's never billed here.</summary>
    static async Task<string?> ChargeAsync(AppDb db, Outlet o, HotelBooking b, HotelService s, int? stayId, int userId, DateTimeOffset now)
    {
        if (s.Partner is not null || b.Amount == 0) return null;
        Stay? stay;
        if (stayId is int id)
        {
            stay = await Stays.LockAsync(db, o.Id, id);
            if (stay?.Status is not (StayStatus.Booked or StayStatus.InHouse)) return "Pick a guest whose bill is still open.";
        }
        else
        {
            var day = DateOnly.FromDateTime(Local(o, b.StartAt));
            stay = new Stay { OutletId = o.Id, Visit = true, Status = StayStatus.Booked, Arrive = day, Depart = day, Adults = b.People, GuestName = b.Name, Phone = b.Phone, Email = b.Email,
                Source = b.Web ? "Website" : "Walk-in", Meals = "None", Currency = b.Currency, CreatedAt = now, CreatedByUserId = userId };
            db.Stays.Add(stay);
            await db.SaveChangesAsync();
        }
        var line = Stays.Add(db, stay, StayEntryKind.Extra, b.Amount, LineText(o, s, b), userId, now, Quantity(s, b.People, b.Hours));
        await db.SaveChangesAsync();
        (b.StayId, b.EntryId) = (stay.Id, line.Id);
        return null;
    }

    static bool HasMoney(Stay s) => s.Entries.Where(Stays.IsMoney).Sum(e => e.Amount) != 0;
    static StayEntry? LiveLine(Stay s, long? id) => s.Entries.FirstOrDefault(e => e.Id == id && s.Entries.All(x => x.VoidsId != e.Id));

    /// <summary>A room booking was cancelled, and what was booked with it goes too. The caller has taken the lines off the bill, and saves.</summary>
    internal static async Task CancelWithStayAsync(AppDb db, int stayId)
    {
        foreach (var b in await db.HotelBookings.Where(b => b.StayId == stayId && b.Status == HotelBookingStatus.Confirmed).ToListAsync()) b.Status = HotelBookingStatus.Cancelled;
    }

    static Task TellAsync(AppDb db, ISmsSender sms, Outlet o, HotelBooking b, string what, string news, IConfiguration cfg, DateTimeOffset now) =>
        Bookings.TextAsync(db, sms, o, b.Phone, $"{o.Name}: your booking of {what} for {(b.Arrive is DateOnly d ? d.ToString("d MMM", CultureInfo.InvariantCulture) : Bookings.When(o, b.StartAt))} {news} {Link(cfg, b.Code)}", now);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/hotel/bookings").WithTags("Hotel").ForOutlet(Roles.HotelRoles);

        async Task<IResult> RowAsync(AppDb db, Outlet o, int id, IConfiguration cfg, DateTimeOffset now) =>
            Results.Ok((await RowsAsync(db, o, [await db.HotelBookings.AsNoTracking().SingleAsync(b => b.Id == id)], Pos.Today(Countries.Get(o.CountryCode), now), cfg))[0]);

        // What's waiting for an answer, and what is booked from a day on.
        g.MapGet("/", async (int outletId, DateOnly? from, int? days, AppDb db, IConfiguration cfg, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var today = Pos.Today(c, clock.GetUtcNow());
            var (f, n) = (from ?? today, Math.Clamp(days ?? 7, 1, 366));
            var (start, end) = (At(o, f, "00:00"), At(o, f.AddDays(n), "00:00"));
            var requests = await db.HotelBookings.AsNoTracking().Where(b => b.OutletId == outletId && b.Status == HotelBookingStatus.Requested).OrderBy(b => b.CreatedAt).Take(200).ToListAsync();
            var booked = await db.HotelBookings.AsNoTracking().Where(b => b.OutletId == outletId && b.ServiceId != null && b.Status != HotelBookingStatus.Requested && b.StartAt < end && b.EndAt > start)
                .OrderBy(b => b.StartAt).ThenBy(b => b.Id).Take(500).ToListAsync();
            var services = await db.HotelServices.Where(s => s.OutletId == outletId).OrderBy(s => s.Kind).ThenBy(s => s.Name).ToListAsync();
            return Results.Ok(new HotelDiary(today, f, n, c.Currency, HotelServices.Listed(o), await RowsAsync(db, o, requests, today, cfg), await RowsAsync(db, o, booked, today, cfg),
                services.Select(HotelServices.ToDto).ToList()));
        });

        g.MapPost("/", async (int outletId, SaveHotelBooking req, AppDb db, HttpContext http, IConfiguration cfg, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (!o.Hotel) return Results.Conflict("A manager must switch the hotel on first.");
            var now = clock.GetUtcNow();
            var today = Pos.Today(Countries.Get(o.CountryCode), now);
            var s = await db.HotelServices.SingleOrDefaultAsync(x => x.Id == req.ServiceId && x.OutletId == outletId && x.Active);
            if (s is null) return Bad("Pick a service.");
            if (Problem(s, req, today) is { } error) return Bad(error);
            if (req.Date < today) return Bad("Pick today or a later day.");
            var price = R(req.Price ?? s.Price);
            if (price < s.Price && !http.User.CanUseOutlet(outletId, Roles.Manager)) return Bad($"Only a manager can go below {Invoicing.Money(s.Price)}.");
            var (start, end) = Span(o, s, req);
            await using var tx = await db.Database.BeginTransactionAsync();
            await Rooms.LockAsync(db, outletId);
            if (await FullAsync(db, s, start, end, req.People) is { } full) return Results.Conflict(full);
            var b = new HotelBooking
            {
                OutletId = outletId, Code = TableQr.NewToken(), ServiceId = s.Id, StartAt = start, EndAt = end, Status = HotelBookingStatus.Confirmed, Name = req.Name.Trim(), Phone = Rooms.Clean(req.Phone, 20),
                Email = Rooms.Clean(req.Email, 120), People = req.People, Hours = s.Per == ServicePer.Hour ? req.Hours : null, UnitPrice = price, Amount = price * Quantity(s, req.People, req.Hours),
                Currency = Countries.Get(o.CountryCode).Currency, Note = Rooms.Clean(req.Note, 300), CreatedAt = now, CreatedByUserId = http.User.UserId(),
            };
            if (b.Amount > 9_999_999) return Bad("Check the price.");
            if (await ChargeAsync(db, o, b, s, req.StayId, http.User.UserId(), now) is { } billError) return Bad(billError);
            db.HotelBookings.Add(b);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            http.AuditNote($"booking {b.Id}: {s.Name}, {req.Date:yyyy-MM-dd} {req.Time}, {b.Amount} {b.Currency}");
            return await RowAsync(db, o, b.Id, cfg, now);
        });

        // Every change to a booking: hold the hotel's bookings, read it fresh, change it, save.
        async Task<IResult> ChangeAsync(int outletId, int id, AppDb db, IConfiguration cfg, TimeProvider clock, Func<Outlet, HotelBooking, HotelService?, DateTimeOffset, Task<IResult?>> change,
            Func<Outlet, HotelBooking, string, DateTimeOffset, Task>? after = null)
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var now = clock.GetUtcNow();
            await using var tx = await db.Database.BeginTransactionAsync();
            await Rooms.LockAsync(db, outletId);
            var b = await db.HotelBookings.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (b is null) return Results.NotFound();
            var s = await db.HotelServices.FindAsync(b.ServiceId ?? 0);
            if (await change(o, b, s, now) is { } error) return error;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            if (after is not null) await after(o, b, s?.Name ?? (await db.RoomTypes.FindAsync(b.TypeId))!.Name, now);
            return await RowAsync(db, o, id, cfg, now);
        }

        g.MapPut("/{id:int}", (int outletId, int id, SaveHotelBooking req, AppDb db, HttpContext http, IConfiguration cfg, TimeProvider clock) => ChangeAsync(outletId, id, db, cfg, clock, async (o, b, s, now) =>
        {
            var manager = http.User.CanUseOutlet(outletId, Roles.Manager);
            if (s is null) return Results.Conflict("This is a room. Change it under Front desk after confirming it.");
            if (b.Status is not (HotelBookingStatus.Requested or HotelBookingStatus.Confirmed)) return Results.Conflict("This booking is over.");
            if (req.ServiceId != b.ServiceId) return Results.Conflict("Cancel this booking and book the other service.");
            var today = Pos.Today(Countries.Get(o.CountryCode), now);
            if (Problem(s, req, today) is { } error) return Bad(error);
            var (start, end) = Span(o, s, req);
            if (start != b.StartAt && req.Date < today) return Bad("Pick today or a later day.");
            var price = R(req.Price ?? b.UnitPrice);
            if (price < s.Price && price < b.UnitPrice && !manager) return Bad($"Only a manager can go below {Invoicing.Money(s.Price)}.");
            var amount = price * Quantity(s, req.People, req.Hours);
            if (amount > 9_999_999) return Bad("Check the price.");
            if (b.Status == HotelBookingStatus.Confirmed)
            {
                if (amount < b.Amount && b.StartAt <= now && !manager) return Bad("It has started, so only a manager can take something off the bill.");
                if ((start != b.StartAt || end != b.EndAt || req.People > b.People) && await FullAsync(db, s, start, end, req.People, b.Id) is { } full) return Results.Conflict(full);
            }
            var stay = b.StayId is int sid ? (await Stays.LockAsync(db, outletId, sid))! : null;
            var open = stay?.Status is StayStatus.Booked or StayStatus.InHouse;
            if (stay is not null && !open && amount != b.Amount) return Results.Conflict("The bill is already closed, so the price can't change. Give money back from the bill, or book the rest separately.");
            var before = LineText(o, s, b);
            var wasAmount = b.Amount;
            (b.StartAt, b.EndAt, b.Name, b.Phone, b.Email, b.People) = (start, end, req.Name.Trim(), Rooms.Clean(req.Phone, 20), Rooms.Clean(req.Email, 120), req.People);
            (b.Hours, b.UnitPrice, b.Amount, b.Note) = (s.Per == ServicePer.Hour ? req.Hours : null, price, amount, Rooms.Clean(req.Note, 300));
            if (b.Status == HotelBookingStatus.Confirmed && stay is null && await ChargeAsync(db, o, b, s, null, http.User.UserId(), now) is { } billError) return Bad(billError);
            if (stay is { Visit: true } && open) (stay.GuestName, stay.Phone, stay.Email, stay.Adults) = (b.Name, b.Phone, b.Email, b.People);
            if (stay is not null && open && (wasAmount != amount || before != LineText(o, s, b)))
            {
                if (LiveLine(stay, b.EntryId) is { } line) Stays.Void(db, stay, line, http.User.UserId(), now);
                await db.SaveChangesAsync();
                b.EntryId = null;
                if (amount > 0 && await ChargeAsync(db, o, b, s, stay.Id, http.User.UserId(), now) is { } again) return Bad(again);
            }
            http.AuditNote($"booking {b.Id}: {s.Name}, {req.Date:yyyy-MM-dd} {req.Time}, {wasAmount} to {amount}");
            return null;
        }));

        g.MapPost("/{id:int}/confirm", (int outletId, int id, ConfirmHotelBooking req, AppDb db, ISmsSender sms, HttpContext http, IConfiguration cfg, TimeProvider clock) => ChangeAsync(outletId, id, db, cfg, clock, async (o, b, s, now) =>
        {
            if (b.Status != HotelBookingStatus.Requested) return Results.Conflict("This request was already answered.");
            var today = Pos.Today(Countries.Get(o.CountryCode), now);
            if (s is not null)
            {
                if (b.EndAt <= now) return Results.Conflict("That time has passed. Decline it, or change the time first.");
                if (await FullAsync(db, s, b.StartAt, b.EndAt, b.People) is { } full) return Results.Conflict(full);
                if (await ChargeAsync(db, o, b, s, req.StayId, http.User.UserId(), now) is { } billError) return Bad(billError);
            }
            else
            {
                if (b.Arrive < today) return Results.Conflict("The first night has passed. Decline it, or book the room yourself.");
                if (await Stays.FreeProblemAsync(db, outletId, b.TypeId!.Value, null, b.Arrive!.Value, b.Depart!.Value, today, null) is { } full) return Results.Conflict(full);
                var stay = new Stay { OutletId = outletId, TypeId = b.TypeId, Status = StayStatus.Booked, Arrive = b.Arrive.Value, Depart = b.Depart.Value, Adults = b.People, Children = b.Children, GuestName = b.Name,
                    Phone = b.Phone, Email = b.Email, Source = "Website", Meals = "None", Rate = b.UnitPrice, Currency = b.Currency, Note = b.Note, CreatedAt = now, CreatedByUserId = http.User.UserId() };
                db.Stays.Add(stay);
                await db.SaveChangesAsync();
                b.StayId = stay.Id;
            }
            b.Status = HotelBookingStatus.Confirmed;
            http.AuditNote($"booking {b.Id}, {b.Amount} {b.Currency}");
            return null;
        }, (o, b, what, now) => TellAsync(db, sms, o, b, what, "is confirmed.", cfg, now)));

        g.MapPost("/{id:int}/decline", (int outletId, int id, DeclineHotelBooking req, AppDb db, ISmsSender sms, HttpContext http, IConfiguration cfg, TimeProvider clock) => ChangeAsync(outletId, id, db, cfg, clock, (o, b, s, now) =>
        {
            if (Rooms.Clean(req.Reason, 200) is not { } reason) return Task.FromResult<IResult?>(Bad("Tell the guest why."));
            if (b.Status != HotelBookingStatus.Requested) return Task.FromResult<IResult?>(Results.Conflict("This request was already answered."));
            (b.Status, b.Reason) = (HotelBookingStatus.Declined, reason);
            http.AuditNote($"booking {b.Id}: {reason}");
            return Task.FromResult<IResult?>(null);
        }, (o, b, what, now) => TellAsync(db, sms, o, b, what, $"can't be made: {b.Reason}", cfg, now)));

        g.MapPost("/{id:int}/done", (int outletId, int id, AppDb db, HttpContext http, IConfiguration cfg, TimeProvider clock) => ChangeAsync(outletId, id, db, cfg, clock, (o, b, s, now) =>
        {
            if (b.Status != HotelBookingStatus.Confirmed || s is null) return Task.FromResult<IResult?>(Results.Conflict("Only a confirmed service can be marked done."));
            if (b.StartAt > now) return Task.FromResult<IResult?>(Results.Conflict("It hasn't started yet."));
            b.Status = HotelBookingStatus.Done;
            http.AuditNote($"booking {b.Id}: {s.Name}");
            return Task.FromResult<IResult?>(null);
        }));

        g.MapPost("/{id:int}/cancel", (int outletId, int id, CancelHotelBooking req, AppDb db, ISmsSender sms, HttpContext http, IConfiguration cfg, TimeProvider clock) => ChangeAsync(outletId, id, db, cfg, clock, async (o, b, s, now) =>
        {
            if (Rooms.Clean(req.Reason, 200) is not { } reason) return Bad("Say why it's cancelled.");
            if (s is null) return Results.Conflict("This is a room. Cancel it under Front desk.");
            if (b.Status != HotelBookingStatus.Confirmed) return Results.Conflict("Only a confirmed booking can be cancelled.");
            if (req.NoShow && b.StartAt > now) return Results.Conflict("It hasn't started yet, so they can still come.");
            var stay = b.StayId is int sid ? await Stays.LockAsync(db, outletId, sid) : null;
            if (stay is not null && LiveLine(stay, b.EntryId) is { } line && !req.KeepCharge)
            {
                var open = stay.Status is StayStatus.Booked or StayStatus.InHouse;
                // Money was taken, or the service already began: taking it off the bill could hide cash, so a manager does it.
                if ((!open || b.StartAt <= now || stay.Visit && HasMoney(stay)) && !http.User.CanUseOutlet(outletId, Roles.Manager)) return Results.Forbid();
                if (open)
                {
                    Stays.Void(db, stay, line, http.User.UserId(), now);
                    await db.SaveChangesAsync();
                    if (stay.Visit && stay.Entries.All(e => e.Kind != StayEntryKind.Extra || e.VoidsId is not null || LiveLine(stay, e.Id) is null))
                    {
                        foreach (var d in stay.Entries.Where(e => e.Kind == StayEntryKind.Discount && e.VoidsId is null && LiveLine(stay, e.Id) is not null).ToList()) Stays.Void(db, stay, d, http.User.UserId(), now);
                        // Nothing left on a bill nobody paid. If money was paid, the bill stays open until a manager gives it back or keeps it.
                        if (!HasMoney(stay)) (stay.Status, stay.CancelReason) = (StayStatus.Cancelled, reason);
                    }
                }
            }
            (b.Status, b.Reason) = (req.NoShow ? HotelBookingStatus.NoShow : HotelBookingStatus.Cancelled, reason);
            http.AuditNote($"booking {b.Id}: {s.Name}, {(req.KeepCharge ? "charge kept" : "charge taken off")}, {reason}");
            return null;
        }, (o, b, what, now) => b.Status == HotelBookingStatus.NoShow ? Task.CompletedTask : TellAsync(db, sms, o, b, what, $"was cancelled: {b.Reason}", cfg, now)));
    }
}
