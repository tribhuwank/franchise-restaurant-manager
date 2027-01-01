using System.Globalization;
using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record BookingDto(int Id, string Code, string Name, string Phone, int PartySize, DateTimeOffset At, int Minutes, int? TableId, string? Table,
    string? Note, string Status, string Source, bool Reminded, string Link);
public record WaitDto(int Id, string Code, string Name, string? Phone, int PartySize, int QuoteMinutes, string Status, DateTimeOffset AddedAt,
    DateTimeOffset? NotifiedAt, int Position, string Link);
public record BookingSettings(bool Bookings, string Hours, int MaxParty, bool Sms);
public record BookingDay(string Date, IReadOnlyList<BookingDto> Bookings, IReadOnlyList<WaitDto> Waiting, BookingSettings Settings);
public record SaveBooking(string Name, string Phone, int PartySize, DateTimeOffset At, int? TableId = null, string? Note = null, int? Minutes = null);
public record SeatBooking(int? TableId);
public record NewWait(string Name, string? Phone, int PartySize, int? QuoteMinutes = null);
public record SaveBookingSettings(bool Bookings, string? Hours, int? MaxParty);
public record WebBooking(string Name, string Phone, int PartySize, DateTimeOffset At, string? Note = null);
public record Slot(DateTimeOffset At, string Label, bool Free);
public record SlotDay(string Outlet, string Date, bool Open, string? Closed, int MaxParty, string? Phone, IReadOnlyList<Slot> Slots);
public record GuestBooking(string Code, string Outlet, string? OutletPhone, string? Address, string Name, int PartySize, DateTimeOffset At, string When,
    string Status, bool CanCancel);
public record GuestWait(string Outlet, string Name, int PartySize, string Status, int Position, int QuoteMinutes, DateTimeOffset AddedAt);

/// <summary>
/// Table bookings and the walk-in waitlist. Guests book on the website or staff book for them; each booking holds the smallest
/// free table that fits. Texts (confirmation, a reminder two hours before, "your table is ready") go through the outlet's own
/// Android phone running SMS Gateway for Android, so there is no SMS bill beyond the SIM plan.
/// </summary>
public static class Bookings
{
    public const int DefaultMinutes = 90;
    public const int DefaultMaxParty = 10;
    public const string DefaultHours = "11:00-21:30";
    const int SlotMinutes = 30, MinLeadMinutes = 30, DaysAhead = 30;

    public static TimeZoneInfo Zone(Outlet o) => TimeZoneInfo.FindSystemTimeZoneById(Countries.Get(o.CountryCode).TimeZone);

    public static (TimeOnly Open, TimeOnly Close)? ParseHours(string? s)
    {
        var parts = (s ?? DefaultHours).Split('-', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || !TimeOnly.TryParseExact(parts[0], "HH:mm", out var a) || !TimeOnly.TryParseExact(parts[1], "HH:mm", out var b) || b <= a) return null;
        return (a, b);
    }

    public static string When(Outlet o, DateTimeOffset at) =>
        TimeZoneInfo.ConvertTime(at, Zone(o)).ToString("ddd d MMM, h:mm tt", CultureInfo.InvariantCulture);

    static string Link(IConfiguration cfg, string path) => $"{Hosting.CurrentRestaurant.SiteUrl(cfg)}{path}";

    static readonly BookingStatus[] Holding = [BookingStatus.Booked, BookingStatus.Seated];

    /// <summary>The smallest active table that seats the party and isn't held by another booking around that time.</summary>
    public static DiningTable? FreeTable(List<DiningTable> tables, List<Reservation> bookings, DateTimeOffset at, int minutes, int size, int? exceptId = null) =>
        tables.Where(t => t.Active && t.Seats >= size)
            .Where(t => !bookings.Any(b => b.Id != exceptId && b.TableId == t.Id && Holding.Contains(b.Status) && b.At < at.AddMinutes(minutes) && at < b.At.AddMinutes(b.Minutes)))
            .OrderBy(t => t.Seats).ThenBy(t => t.SortOrder).ThenBy(t => t.Id).FirstOrDefault();

    /// <summary>One booking at a time per outlet, from finding a free table until it is saved. Call it in a transaction.</summary>
    static Task LockAsync(AppDb db, int outletId) => db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(5, {outletId})");

    static async Task<(List<DiningTable> Tables, List<Reservation> Bookings)> LoadAsync(AppDb db, int outletId, DateTimeOffset from, DateTimeOffset to) =>
        (await db.Tables.Where(t => t.OutletId == outletId).ToListAsync(),
         await db.Reservations.Where(b => b.OutletId == outletId && b.At < to && b.At > from.AddHours(-12)).ToListAsync());

    static BookingDto Dto(Reservation b, List<DiningTable> tables, IConfiguration cfg) =>
        new(b.Id, b.Code, b.Name, b.Phone, b.PartySize, b.At, b.Minutes, b.TableId, tables.FirstOrDefault(t => t.Id == b.TableId)?.Name, b.Note,
            b.Status.ToString(), b.Source, b.ReminderSentAt is not null, Link(cfg, $"/booking/{b.Code}"));

    static WaitDto Dto(WaitEntry w, List<WaitEntry> queue, IConfiguration cfg) =>
        new(w.Id, w.Code, w.Name, w.Phone, w.PartySize, w.QuoteMinutes, w.Status.ToString(), w.AddedAt, w.NotifiedAt,
            queue.Where(x => x.Status is WaitStatus.Waiting or WaitStatus.Notified).OrderBy(x => x.AddedAt).ThenBy(x => x.Id).ToList().FindIndex(x => x.Id == w.Id) + 1,
            Link(cfg, $"/wait/{w.Code}"));

    static BookingSettings Settings(Outlet o) =>
        new(o.Bookings, o.BookingHours ?? DefaultHours, o.BookingMaxParty ?? DefaultMaxParty, o.SmsAlerts && !string.IsNullOrEmpty(o.SmsGatewayUrl));

    static IResult Problem(string field, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    /// <summary>Checks the parts of a booking both guests and staff fill in. Returns the 10-digit phone, or an error.</summary>
    static (string? Phone, IResult? Error) Check(Outlet o, string name, string phone, int size, int maxParty)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80) return (null, Problem("name", "Enter a name, up to 80 letters."));
        if (Loyalty.NormalizePhone(o.CountryCode, phone) is not { } p) return (null, Problem("phone", $"Enter a {Countries.Get(o.CountryCode).Name} mobile number."));
        if (size < 1 || size > maxParty) return (null, Problem("partySize", $"Book for 1 to {maxParty} people."));
        return (p, null);
    }

    /// <summary>Sends one text through the outlet's SMS gateway phone, if it has one, and logs it. False when nothing was sent.</summary>
    public static async Task<bool> TextAsync(AppDb db, ISmsSender sms, Outlet o, string? phone, string text, DateTimeOffset now, CancellationToken ct = default, string? secret = null)
    {
        if (!o.SmsAlerts || string.IsNullOrEmpty(o.SmsGatewayUrl) || AlertSender.E164(o.CountryCode, phone) is not { } to) return false;
        var r = await sms.SendAsync(o.SmsGatewayUrl, o.SmsGatewayUser ?? "", o.SmsGatewayPassword ?? "", to, text, ct);
        if (secret is not null) text = text.Replace(secret, "••••••"); // staff can read the log
        db.AlertLogs.Add(new AlertLog { OutletId = o.Id, At = now, Channel = "sms", To = to, Text = text.Length > 500 ? text[..500] : text, Sent = r.Sent,
            Error = r.Error is { Length: > 300 } e ? e[..300] : r.Error });
        await db.SaveChangesAsync(ct);
        return r.Sent;
    }

    static string Confirmation(Outlet o, Reservation b, IConfiguration cfg) =>
        $"{Brand.Name} {o.Name}: table for {b.PartySize} booked for {When(o, b.At)}. See or cancel: {Link(cfg, $"/booking/{b.Code}")}";

    /// <summary>Texts a reminder to guests whose booking is within the next few hours. Bookings made that close to the time don't get one.</summary>
    public static async Task<int> RemindAsync(AppDb db, ISmsSender sms, IConfiguration cfg, DateTimeOffset now, CancellationToken ct = default)
    {
        var hours = cfg.GetValue("Bookings:ReminderHours", 2.0);
        var due = await db.Reservations.Where(b => b.Status == BookingStatus.Booked && b.ReminderSentAt == null && b.At > now && b.At <= now.AddHours(hours)).ToListAsync(ct);
        var sent = 0;
        foreach (var b in due)
        {
            b.ReminderSentAt = now;
            if (b.CreatedAt > b.At.AddHours(-hours - 1)) continue;
            var o = await db.Outlets.FindAsync([b.OutletId], ct);
            if (o is null) continue;
            var text = $"{Brand.Name} {o.Name}: see you at {TimeZoneInfo.ConvertTime(b.At, Zone(o)).ToString("h:mm tt", CultureInfo.InvariantCulture)} today, table for {b.PartySize}. Can't make it? Cancel: {Link(cfg, $"/booking/{b.Code}")}";
            if (await TextAsync(db, sms, o, b.Phone, text, now, ct)) sent++;
        }
        await db.SaveChangesAsync(ct);
        return sent;
    }

    static async Task<IResult?> OpenTabAsync(AppDb db, int outletId, DiningTable t, int covers, ClaimsPrincipal user, DateTimeOffset now, Action<int> opened,
        string? name = null, string? phone = null)
    {
        if (!t.Active) return Results.Conflict($"{t.Name} isn't in use.");
        if (await db.Tabs.AnyAsync(x => x.TableId == t.Id && x.Status == TabStatus.Open)) return Results.Conflict($"{t.Name} already has guests.");
        // A loyalty member with the same phone is the known guest, so front of house sees their allergies and likes.
        int? member = null;
        if (phone is not null)
        {
            var cc = await db.Outlets.Where(o => o.Id == outletId).Select(o => o.CountryCode).SingleAsync();
            member = await db.Customers.Where(c => c.CountryCode == cc && c.Phone == phone).Select(c => (int?)c.Id).SingleOrDefaultAsync();
        }
        var tab = new TableTab { OutletId = outletId, TableId = t.Id, Covers = covers, Status = TabStatus.Open, OpenedAt = now, OpenedByUserId = user.UserId(),
            CustomerId = member, GuestName = name };
        db.Tabs.Add(tab);
        await db.SaveChangesAsync();
        opened(tab.Id);
        return null;
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var s = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Bookings").ForOutlet(Roles.TableRoles);

        // One day's bookings (local date) and everyone on the waitlist now.
        s.MapGet("/bookings", async (int outletId, string? date, AppDb db, IConfiguration cfg, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var tz = Zone(o);
            var day = DateOnly.TryParse(date, CultureInfo.InvariantCulture, out var d) ? d : DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), tz).DateTime);
            var from = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), tz.GetUtcOffset(day.ToDateTime(TimeOnly.MinValue))).ToUniversalTime();
            var to = from.AddDays(1);
            var tables = await db.Tables.Where(t => t.OutletId == outletId).ToListAsync();
            var list = await db.Reservations.Where(b => b.OutletId == outletId && b.At >= from && b.At < to).OrderBy(b => b.At).ThenBy(b => b.Id).ToListAsync();
            var queue = await db.WaitList.Where(w => w.OutletId == outletId && (w.Status == WaitStatus.Waiting || w.Status == WaitStatus.Notified)).OrderBy(w => w.AddedAt).ToListAsync();
            return Results.Ok(new BookingDay(day.ToString("yyyy-MM-dd"), list.Select(b => Dto(b, tables, cfg)).ToList(), queue.Select(w => Dto(w, queue, cfg)).ToList(), Settings(o)));
        });

        s.MapPost("/bookings", async (int outletId, SaveBooking req, AppDb db, ISmsSender sms, IConfiguration cfg, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var (phone, error) = Check(o, req.Name, req.Phone, req.PartySize, 100);
            if (error is not null) return error;
            var now = clock.GetUtcNow();
            var at = req.At.ToUniversalTime();
            if (at < now.AddMinutes(-15)) return Problem("at", "Pick a time from now on.");
            var minutes = req.Minutes is int m and >= 30 and <= 360 ? m : DefaultMinutes;
            await using var tx = await db.Database.BeginTransactionAsync();
            await LockAsync(db, outletId);
            var (tables, bookings) = await LoadAsync(db, outletId, at, at.AddMinutes(minutes));
            DiningTable? table;
            if (req.TableId is int tid)
            {
                table = tables.SingleOrDefault(t => t.Id == tid && t.Active);
                if (table is null) return Problem("tableId", "Pick one of this outlet's tables.");
                if (FreeTable([table], bookings, at, minutes, 1) is null) return Results.Conflict($"{table.Name} is booked around then.");
            }
            else table = FreeTable(tables, bookings, at, minutes, req.PartySize);
            if (table is null) return Results.Conflict($"No table for {req.PartySize} is free around then. Pick a table yourself or another time.");
            var b = new Reservation { OutletId = outletId, Code = TableQr.NewToken(), Name = req.Name.Trim(), Phone = phone!, PartySize = req.PartySize, At = at,
                Minutes = minutes, TableId = table.Id, Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim()[..Math.Min(300, req.Note.Trim().Length)],
                Status = BookingStatus.Booked, Source = "staff", CreatedAt = now };
            db.Reservations.Add(b);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await TextAsync(db, sms, o, b.Phone, Confirmation(o, b, cfg), now);
            return Results.Created($"/api/outlets/{outletId}/bookings/{b.Id}", Dto(b, tables, cfg));
        });

        s.MapPut("/bookings/{id:int}", async (int outletId, int id, SaveBooking req, AppDb db, IConfiguration cfg) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var b = await db.Reservations.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (o is null || b is null) return Results.NotFound();
            if (b.Status != BookingStatus.Booked) return Results.Conflict("Only upcoming bookings can be changed.");
            var (phone, error) = Check(o, req.Name, req.Phone, req.PartySize, 100);
            if (error is not null) return error;
            var at = req.At.ToUniversalTime();
            var minutes = req.Minutes is int m and >= 30 and <= 360 ? m : b.Minutes;
            await using var tx = await db.Database.BeginTransactionAsync();
            await LockAsync(db, outletId);
            var (tables, bookings) = await LoadAsync(db, outletId, at, at.AddMinutes(minutes));
            var table = req.TableId is int tid ? tables.SingleOrDefault(t => t.Id == tid && t.Active) : null;
            if (req.TableId is not null && table is null) return Problem("tableId", "Pick one of this outlet's tables.");
            table = table is null ? FreeTable(tables, bookings, at, minutes, req.PartySize, b.Id) : FreeTable([table], bookings, at, minutes, 1, b.Id);
            if (table is null) return Results.Conflict("That table or time is taken. Pick another.");
            if (at != b.At) b.ReminderSentAt = null;
            (b.Name, b.Phone, b.PartySize, b.At, b.Minutes, b.TableId) = (req.Name.Trim(), phone!, req.PartySize, at, minutes, table.Id);
            b.Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim()[..Math.Min(300, req.Note.Trim().Length)];
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Ok(Dto(b, tables, cfg));
        });

        // Guests have arrived: open a bill on their table (or the one staff pick).
        s.MapPost("/bookings/{id:int}/seat", async (int outletId, int id, SeatBooking req, AppDb db, IConfiguration cfg, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var b = await db.Reservations.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (b is null) return Results.NotFound();
            if (b.Status != BookingStatus.Booked) return Results.Conflict("This booking isn't waiting to be seated.");
            var tables = await db.Tables.Where(t => t.OutletId == outletId).ToListAsync();
            var t = tables.SingleOrDefault(x => x.Id == (req.TableId ?? b.TableId));
            if (t is null) return Problem("tableId", "Pick a table.");
            var fail = await OpenTabAsync(db, outletId, t, b.PartySize, user, clock.GetUtcNow(), tab => b.TabId = tab, b.Name, b.Phone);
            if (fail is not null) return fail;
            (b.Status, b.TableId) = (BookingStatus.Seated, t.Id);
            await db.SaveChangesAsync();
            return Results.Ok(Dto(b, tables, cfg));
        });

        s.MapPost("/bookings/{id:int}/cancel", (int outletId, int id, AppDb db, IConfiguration cfg) => SetStatus(outletId, id, BookingStatus.Cancelled, db, cfg));
        s.MapPost("/bookings/{id:int}/no-show", (int outletId, int id, AppDb db, IConfiguration cfg) => SetStatus(outletId, id, BookingStatus.NoShow, db, cfg));

        // ---- Waitlist ----
        s.MapPost("/waitlist", async (int outletId, NewWait req, AppDb db, ISmsSender sms, IConfiguration cfg, Settings settings, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Trim().Length > 80) return Problem("name", "Enter a name, up to 80 letters.");
            if (req.PartySize is < 1 or > 100) return Problem("partySize", "Enter how many people, 1 to 100.");
            string? phone = null;
            if (!string.IsNullOrWhiteSpace(req.Phone) && (phone = Loyalty.NormalizePhone(o.CountryCode, req.Phone)) is null)
                return Problem("phone", $"Enter a {Countries.Get(o.CountryCode).Name} mobile number, or leave it empty.");
            var now = clock.GetUtcNow();
            var ahead = await db.WaitList.CountAsync(w => w.OutletId == outletId && (w.Status == WaitStatus.Waiting || w.Status == WaitStatus.Notified));
            // A starting guess staff can change (Settings page: first wait, plus extra per party ahead).
            var quote = req.QuoteMinutes is int q and >= 0 and <= 240 ? q : settings.Int(SettingKeys.WaitBase) + settings.Int(SettingKeys.WaitPerParty) * ahead;
            var w = new WaitEntry { OutletId = outletId, Code = TableQr.NewToken(), Name = req.Name.Trim(), Phone = phone, PartySize = req.PartySize, QuoteMinutes = quote,
                Status = WaitStatus.Waiting, AddedAt = now };
            db.WaitList.Add(w);
            await db.SaveChangesAsync();
            await TextAsync(db, sms, o, phone, $"{Brand.Name} {o.Name}: you're on the list for {w.PartySize}, about {quote} min. See your place: {Link(cfg, $"/wait/{w.Code}")}", now);
            var queue = await db.WaitList.Where(x => x.OutletId == outletId && (x.Status == WaitStatus.Waiting || x.Status == WaitStatus.Notified)).ToListAsync();
            return Results.Created($"/api/outlets/{outletId}/waitlist/{w.Id}", Dto(w, queue, cfg));
        });

        // The table is ready: text the party to come to the door.
        s.MapPost("/waitlist/{id:int}/ready", async (int outletId, int id, AppDb db, ISmsSender sms, IConfiguration cfg, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var w = await db.WaitList.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (o is null || w is null) return Results.NotFound();
            if (w.Status is not (WaitStatus.Waiting or WaitStatus.Notified)) return Results.Conflict("This party isn't waiting.");
            var now = clock.GetUtcNow();
            (w.Status, w.NotifiedAt) = (WaitStatus.Notified, now);
            await db.SaveChangesAsync();
            var texted = await TextAsync(db, sms, o, w.Phone, $"{Brand.Name} {o.Name}: your table is ready! Please come to the front desk.", now);
            var queue = await db.WaitList.Where(x => x.OutletId == outletId && (x.Status == WaitStatus.Waiting || x.Status == WaitStatus.Notified)).ToListAsync();
            return Results.Ok(new { entry = Dto(w, queue, cfg), texted });
        });

        s.MapPost("/waitlist/{id:int}/seat", async (int outletId, int id, SeatBooking req, AppDb db, IConfiguration cfg, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var w = await db.WaitList.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (w is null) return Results.NotFound();
            if (w.Status is not (WaitStatus.Waiting or WaitStatus.Notified)) return Results.Conflict("This party isn't waiting.");
            var t = await db.Tables.SingleOrDefaultAsync(x => x.Id == req.TableId && x.OutletId == outletId);
            if (t is null) return Problem("tableId", "Pick a table.");
            var now = clock.GetUtcNow();
            var fail = await OpenTabAsync(db, outletId, t, w.PartySize, user, now, tab => w.TabId = tab, w.Name, w.Phone);
            if (fail is not null) return fail;
            (w.Status, w.TableId, w.DoneAt) = (WaitStatus.Seated, t.Id, now);
            await db.SaveChangesAsync();
            return Results.Ok(Dto(w, [w], cfg));
        });

        s.MapPost("/waitlist/{id:int}/left", async (int outletId, int id, AppDb db, IConfiguration cfg, TimeProvider clock) =>
        {
            var w = await db.WaitList.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (w is null) return Results.NotFound();
            if (w.Status is not (WaitStatus.Waiting or WaitStatus.Notified)) return Results.Conflict("This party isn't waiting.");
            (w.Status, w.DoneAt) = (WaitStatus.Left, clock.GetUtcNow());
            await db.SaveChangesAsync();
            return Results.Ok(Dto(w, [], cfg));
        });

        s.MapGet("/booking-settings", async (int outletId, AppDb db) => await db.Outlets.FindAsync(outletId) is { } o ? Results.Ok(Settings(o)) : Results.NotFound());
        s.MapPut("/booking-settings", async (int outletId, SaveBookingSettings req, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (req.Hours is not null && ParseHours(req.Hours) is null) return Problem("hours", "Write the hours like 11:00-21:30.");
            if (req.MaxParty is < 1 or > 50) return Problem("maxParty", "The biggest online party must be 1 to 50.");
            (o.Bookings, o.BookingHours, o.BookingMaxParty) = (req.Bookings, req.Hours?.Replace(" ", ""), req.MaxParty);
            await db.SaveChangesAsync();
            return Results.Ok(Settings(o));
        }).ForOutlet(Roles.Manager);

        // ---- Guests (no sign-in) ----
        var g = app.MapGroup("/api/shop").WithTags("Bookings").AllowAnonymous();

        g.MapGet("/outlets/{outletId:int}/booking-slots", async (int outletId, string? date, int? size, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var tz = Zone(o);
            var now = clock.GetUtcNow();
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, tz).DateTime);
            var day = DateOnly.TryParse(date, CultureInfo.InvariantCulture, out var d) ? d : today;
            var max = o.BookingMaxParty ?? DefaultMaxParty;
            var party = Math.Clamp(size ?? 2, 1, max);
            var closed = !o.Bookings ? "This restaurant isn't taking bookings online. Please call us."
                : day < today || day > today.AddDays(DaysAhead) ? $"Pick a day in the next {DaysAhead} days." : null;
            var slots = new List<Slot>();
            if (closed is null && ParseHours(o.BookingHours) is { } hours)
            {
                var (open, close) = hours;
                var dayStart = TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(open), tz);
                var (tables, bookings) = await LoadAsync(db, outletId, dayStart, dayStart.AddDays(1));
                for (var t = open; t <= close; t = t.AddMinutes(SlotMinutes))
                {
                    var at = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(t), tz), TimeSpan.Zero);
                    if (at < now.AddMinutes(MinLeadMinutes)) continue;
                    slots.Add(new Slot(at, t.ToString("h:mm tt", CultureInfo.InvariantCulture), FreeTable(tables, bookings, at, DefaultMinutes, party) is not null));
                    if (t.AddMinutes(SlotMinutes) < t) break;
                }
            }
            return Results.Ok(new SlotDay(o.Name, day.ToString("yyyy-MM-dd"), closed is null, closed, max, o.Phone, slots));
        });

        g.MapPost("/outlets/{outletId:int}/bookings", async (int outletId, WebBooking req, AppDb db, ISmsSender sms, IConfiguration cfg, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (!o.Bookings) return Problem("outlet", "This restaurant isn't taking bookings online. Please call us.");
            var (phone, error) = Check(o, req.Name, req.Phone, req.PartySize, o.BookingMaxParty ?? DefaultMaxParty);
            if (error is not null) return error;
            var now = clock.GetUtcNow();
            var at = req.At.ToUniversalTime();
            var tz = Zone(o);
            var local = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, tz).DateTime);
            if (at < now.AddMinutes(MinLeadMinutes) || at > now.AddDays(DaysAhead + 1) || ParseHours(o.BookingHours) is not { } h || local < h.Open || local > h.Close || local.Minute % SlotMinutes != 0)
                return Problem("at", "Pick one of the times shown.");
            await using var tx = await db.Database.BeginTransactionAsync();
            await LockAsync(db, outletId);
            // One live booking per phone per day stops one person holding every table.
            var dayStart = at.AddHours(-12);
            if (await db.Reservations.AnyAsync(b => b.OutletId == outletId && b.Phone == phone && b.Status == BookingStatus.Booked && b.At > dayStart && b.At < at.AddHours(12)))
                return Problem("phone", "This number already has a booking around then. Change or cancel that one first.");
            var (tables, bookings) = await LoadAsync(db, outletId, at, at.AddMinutes(DefaultMinutes));
            var table = FreeTable(tables, bookings, at, DefaultMinutes, req.PartySize);
            if (table is null) return Results.Conflict("Sorry, that time was just taken. Please pick another.");
            var b = new Reservation { OutletId = outletId, Code = TableQr.NewToken(), Name = req.Name.Trim(), Phone = phone!, PartySize = req.PartySize, At = at,
                Minutes = DefaultMinutes, TableId = table.Id, Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim()[..Math.Min(300, req.Note.Trim().Length)],
                Status = BookingStatus.Booked, Source = "web", CreatedAt = now };
            db.Reservations.Add(b);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await TextAsync(db, sms, o, b.Phone, Confirmation(o, b, cfg), now);
            return Results.Ok(Guest(o, b, now));
        }).RequireRateLimiting(Shop.RateLimit);

        g.MapGet("/bookings/{code}", async (string code, AppDb db, TimeProvider clock) =>
            await db.Reservations.SingleOrDefaultAsync(b => b.Code == code) is { } b && await db.Outlets.FindAsync(b.OutletId) is { } o
                ? Results.Ok(Guest(o, b, clock.GetUtcNow())) : Results.NotFound());

        g.MapPost("/bookings/{code}/cancel", async (string code, AppDb db, TimeProvider clock) =>
        {
            var b = await db.Reservations.SingleOrDefaultAsync(x => x.Code == code);
            if (b is null || await db.Outlets.FindAsync(b.OutletId) is not { } o) return Results.NotFound();
            var now = clock.GetUtcNow();
            if (!Guest(o, b, now).CanCancel) return Problem("booking", "This booking can't be cancelled any more. Please call the restaurant.");
            b.Status = BookingStatus.Cancelled;
            await db.SaveChangesAsync();
            return Results.Ok(Guest(o, b, now));
        }).RequireRateLimiting(Shop.RateLimit);

        g.MapGet("/wait/{code}", async (string code, AppDb db) =>
        {
            var w = await db.WaitList.SingleOrDefaultAsync(x => x.Code == code);
            if (w is null || await db.Outlets.FindAsync(w.OutletId) is not { } o) return Results.NotFound();
            var queue = await db.WaitList.Where(x => x.OutletId == w.OutletId && (x.Status == WaitStatus.Waiting || x.Status == WaitStatus.Notified)).ToListAsync();
            var pos = queue.OrderBy(x => x.AddedAt).ThenBy(x => x.Id).ToList().FindIndex(x => x.Id == w.Id) + 1;
            return Results.Ok(new GuestWait(o.Name, w.Name, w.PartySize, w.Status.ToString(), pos, w.QuoteMinutes, w.AddedAt));
        });
    }

    static GuestBooking Guest(Outlet o, Reservation b, DateTimeOffset now) =>
        new(b.Code, o.Name, o.Phone, o.Address ?? o.City, b.Name, b.PartySize, b.At, When(o, b.At), b.Status.ToString(), b.Status == BookingStatus.Booked && b.At > now);

    static async Task<IResult> SetStatus(int outletId, int id, BookingStatus status, AppDb db, IConfiguration cfg)
    {
        var b = await db.Reservations.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
        if (b is null) return Results.NotFound();
        if (b.Status != BookingStatus.Booked) return Results.Conflict("Only upcoming bookings can be changed.");
        b.Status = status;
        await db.SaveChangesAsync();
        return Results.Ok(Dto(b, await db.Tables.Where(t => t.OutletId == outletId).ToListAsync(), cfg));
    }
}

/// <summary>Every few minutes, texts reminders for bookings coming up soon.</summary>
public class BookingSweeper(IServiceScopeFactory scopes, Hosting.Restaurants restaurants, IConfiguration cfg, TimeProvider clock, ILogger<BookingSweeper> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var minutes = cfg.GetValue("Bookings:SweepMinutes", 5);
        if (minutes <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutes));
        do
        {
            try
            {
                await restaurants.ForEachAsync("Booking reminders", async () =>
                {
                    using var scope = scopes.CreateScope();
                    await Bookings.RemindAsync(scope.ServiceProvider.GetRequiredService<AppDb>(), scope.ServiceProvider.GetRequiredService<ISmsSender>(), cfg, clock.GetUtcNow(), ct);
                }, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "Booking reminders failed"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
