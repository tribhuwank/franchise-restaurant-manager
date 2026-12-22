using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Hotel;

public record ShopHotel(int Id, string Name, string City);
/// <param name="Free">Whether one is free for the nights asked about. Null when no nights were given.</param>
public record ShopRoom(int Id, string Name, int Sleeps, decimal Rate, string? Note, bool? Free);
public record ShopService(int Id, ServiceKind Kind, string Name, string? Description, decimal Price, ServicePer Per, int? Capacity, int Minutes, IReadOnlyList<string> Times, int NoticeHours,
    string? Partner, string? LicenceNo);
/// <summary>The hotel's page. The seller's name, address, phone, tax number and terms are there because the E-Commerce Act 2081 wants them shown.</summary>
public record ShopHotelPage(int Id, string Name, string City, string LegalName, string Address, string Phone, string TaxLabel, string TaxNumber, string Terms, string CheckIn, string CheckOut,
    string Currency, DateOnly Today, IReadOnlyList<ShopRoom> Rooms, IReadOnlyList<ShopService> Services);
/// <summary>A guest asks for a service (ServiceId, Date, Time, People, Hours) or a room (TypeId, Arrive, Depart, People, Children).</summary>
public record ShopHotelRequest(string Name, string Phone, int People, string? Email = null, string? Note = null, int? ServiceId = null, DateOnly? Date = null, string? Time = null, int? Hours = null,
    int? TypeId = null, DateOnly? Arrive = null, DateOnly? Depart = null, int Children = 0, bool AcceptTerms = false);
public record ShopHotelBooking(string Code, HotelBookingStatus Status, string Hotel, string? HotelPhone, string? Address, string What, ServiceKind? Kind, DateOnly Date, string? Time, DateOnly? Depart,
    string Name, int People, int Children, int? Hours, decimal Amount, string Currency, string? Reason, bool CanCancel, string? Partner, string? LicenceNo, string? Terms, string? CheckIn);

/// <summary>Guests look at a hotel on the website and ask for a room or a service. Nothing is held or charged until the front desk confirms.</summary>
public static class HotelShop
{
    const int OpenPerPhone = 5, DaysAhead = 365;

    static async Task<Outlet?> ListedAsync(AppDb db, int id) => await db.Outlets.FindAsync(id) is { } o && HotelServices.Listed(o) ? o : null;

    static async Task<ShopHotelBooking?> ViewAsync(AppDb db, string code)
    {
        if (code.Length is 0 or > 16 || await db.HotelBookings.AsNoTracking().SingleOrDefaultAsync(x => x.Code == code) is not { } b) return null;
        var o = (await db.Outlets.FindAsync(b.OutletId))!;
        var s = b.ServiceId is int sid ? await db.HotelServices.FindAsync(sid) : null;
        // Once confirmed, a room lives on as a stay: its dates and whether it's still on come from there.
        var stay = s is null && b.StayId is int id ? await db.Stays.AsNoTracking().Include(x => x.Entries).SingleAsync(x => x.Id == id) : null;
        var status = stay?.Status switch { StayStatus.CheckedOut => HotelBookingStatus.Done, StayStatus.Cancelled => HotelBookingStatus.Cancelled, StayStatus.NoShow => HotelBookingStatus.NoShow, _ => b.Status };
        var (arrive, depart) = (stay?.Arrive ?? b.Arrive, stay?.Depart ?? b.Depart);
        var local = TimeZoneInfo.ConvertTime(b.StartAt, Bookings.Zone(o));
        return new(b.Code, status, o.Name, o.Phone, o.Address ?? o.City, s?.Name ?? (await db.RoomTypes.FindAsync(b.TypeId))!.Name, s?.Kind, arrive ?? DateOnly.FromDateTime(local.DateTime),
            s is null ? null : local.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), depart, b.Name, stay?.Adults ?? b.People, stay?.Children ?? b.Children, b.Hours,
            stay is null ? b.Amount : stay.Rate * (stay.Depart.DayNumber - stay.Arrive.DayNumber), b.Currency, b.Reason, b.Status == HotelBookingStatus.Requested, s?.Partner, s?.LicenceNo, o.HotelTerms,
            s is null ? Rooms.SettingsOf(o).CheckIn : null);
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/shop").WithTags("Shop").AllowAnonymous();

        g.MapGet("/hotels", async (AppDb db) =>
            Results.Ok((await db.Outlets.Where(o => o.Hotel && o.HotelOnline).OrderBy(o => o.City).ThenBy(o => o.Name).ToListAsync()).Where(HotelServices.Listed).Select(o => new ShopHotel(o.Id, o.Name, o.City))));

        g.MapGet("/hotels/{id:int}", async (int id, DateOnly? from, DateOnly? to, AppDb db, TimeProvider clock) =>
        {
            if (await ListedAsync(db, id) is not { } o) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var today = Pos.Today(c, clock.GetUtcNow());
            var types = await db.RoomTypes.Where(t => t.OutletId == id && t.Active && db.Rooms.Any(r => r.TypeId == t.Id && r.Active)).OrderBy(t => t.Rate).ToListAsync();
            var free = from is DateOnly f && to is DateOnly t2 && f >= today && t2 > f && t2.DayNumber - f.DayNumber <= Stays.MaxNights
                ? (await Rooms.FreeAsync(db, id, f, t2, today)).ToDictionary(v => v.TypeId, v => v.Free > 0) : null;
            var services = await db.HotelServices.Where(s => s.OutletId == id && s.Active && s.Online).OrderBy(s => s.Kind).ThenBy(s => s.Price).ToListAsync();
            var set = Rooms.SettingsOf(o);
            return Results.Ok(new ShopHotelPage(o.Id, o.Name, o.City, o.LegalName!, o.Address!, o.Phone!, c.TaxRegistrationLabel, o.TaxRegistration!, o.HotelTerms!, set.CheckIn, set.CheckOut, c.Currency, today,
                types.Select(t => new ShopRoom(t.Id, t.Name, t.Sleeps, t.Rate, t.Note, free?.GetValueOrDefault(t.Id))).ToList(),
                services.Select(s => new ShopService(s.Id, s.Kind, s.Name, s.Description, s.Price, s.Per, s.Capacity, s.Minutes, HotelServices.TimesOf(s), s.NoticeHours, s.Partner, s.LicenceNo)).ToList()));
        }).RequireRateLimiting(Shop.RateLimit);

        g.MapPost("/hotels/{id:int}/bookings", async (int id, ShopHotelRequest req, AppDb db, TimeProvider clock) =>
        {
            if (await ListedAsync(db, id) is not { } o) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var now = clock.GetUtcNow();
            var today = Pos.Today(c, now);
            if (!req.AcceptTerms) return Rooms.Bad("Read and accept the hotel's terms first.");
            if (string.IsNullOrWhiteSpace(req.Phone)) return Rooms.Bad("Enter a phone number the hotel can call.");
            var b = new HotelBooking { OutletId = id, Code = TableQr.NewToken(), Name = req.Name?.Trim() ?? "", Phone = Rooms.Clean(req.Phone, 20), Email = Rooms.Clean(req.Email, 120), People = req.People,
                Note = Rooms.Clean(req.Note, 300), Currency = c.Currency, Web = true, Status = HotelBookingStatus.Requested, CreatedAt = now };
            if (req.ServiceId is int sid)
            {
                var s = await db.HotelServices.SingleOrDefaultAsync(x => x.Id == sid && x.OutletId == id && x.Active && x.Online);
                if (s is null) return Rooms.Bad("Pick a service.");
                if (req.Date is not DateOnly date) return Rooms.Bad("Pick a day.");
                var r = new SaveHotelBooking(sid, date, req.Time ?? "", req.People, b.Name, req.Phone, req.Email, req.Hours);
                if (HotelBookings.Problem(s, r, today) is { } error) return Rooms.Bad(error);
                var times = HotelServices.TimesOf(s);
                if (times.Length > 0 && !times.Contains(r.Time)) return Rooms.Bad($"{s.Name} starts at {string.Join(", ", times)}.");
                var (start, end) = HotelBookings.Span(o, s, r);
                if (start < now.AddHours(s.NoticeHours) || start < now) return Rooms.Bad(s.NoticeHours > 0 ? $"Ask at least {s.NoticeHours} hours ahead, or call the hotel." : "That time has passed. Pick a later one.");
                if (date > today.AddDays(DaysAhead)) return Rooms.Bad("Online bookings can be up to a year ahead.");
                if (await HotelBookings.FullAsync(db, s, start, end, req.People) is { } full) return Results.Conflict(full);
                (b.ServiceId, b.StartAt, b.EndAt, b.Hours, b.UnitPrice) = (sid, start, end, s.Per == ServicePer.Hour ? req.Hours : null, s.Price);
                b.Amount = s.Price * (s.Per switch { ServicePer.Person => req.People, ServicePer.Hour => req.Hours!.Value, _ => 1 });
            }
            else
            {
                var t = await db.RoomTypes.SingleOrDefaultAsync(x => x.Id == req.TypeId && x.OutletId == id && x.Active);
                if (t is null) return Rooms.Bad("Pick a room.");
                if (b.Name.Length is 0 or > 80) return Rooms.Bad("Enter your name, up to 80 characters.");
                if (!Stays.PhonePattern().IsMatch(req.Phone.Trim())) return Rooms.Bad("Check the phone number.");
                if (b.Email is not null && !b.Email.Contains('@')) return Rooms.Bad("Check the email address.");
                if (req.Arrive is not DateOnly from || req.Depart is not DateOnly to || from < today || to <= from || to.DayNumber - from.DayNumber > Stays.MaxNights) return Rooms.Bad("Pick the nights, from today on.");
                if (from > today.AddDays(DaysAhead)) return Rooms.Bad("Online bookings can be up to a year ahead.");
                if (req.People < 1 || req.Children < 0 || req.People + req.Children > t.Sleeps) return Rooms.Bad($"{t.Name} sleeps {t.Sleeps}. Ask for a second room for more people.");
                if (await Stays.FreeProblemAsync(db, id, t.Id, null, from, to, today, null) is { } full) return Results.Conflict(full);
                var set = Rooms.SettingsOf(o);
                (b.TypeId, b.Arrive, b.Depart, b.Children, b.UnitPrice, b.Amount) = (t.Id, from, to, req.Children, t.Rate, t.Rate * (to.DayNumber - from.DayNumber));
                (b.StartAt, b.EndAt) = (HotelBookings.At(o, from, set.CheckIn), HotelBookings.At(o, to, set.CheckOut));
            }
            if (b.Amount > 9_999_999) return Rooms.Bad("That's too much to ask for online. Please call the hotel.");
            if (await db.HotelBookings.CountAsync(x => x.OutletId == id && x.Phone == b.Phone && x.Status == HotelBookingStatus.Requested) >= OpenPerPhone)
                return Results.Conflict("This number already has several requests waiting. Please wait for the hotel's answer, or call them.");
            db.HotelBookings.Add(b);
            await db.SaveChangesAsync();
            return Results.Created($"/api/shop/hotel-bookings/{b.Code}", await ViewAsync(db, b.Code));
        }).RequireRateLimiting(Shop.RateLimit);

        g.MapGet("/hotel-bookings/{code}", async (string code, AppDb db) => await ViewAsync(db, code) is { } v ? Results.Ok(v) : Results.NotFound());

        g.MapPost("/hotel-bookings/{code}/cancel", async (string code, AppDb db) =>
        {
            if (code.Length is 0 or > 16 || await db.HotelBookings.Where(b => b.Code == code).Select(b => (int?)b.OutletId).SingleOrDefaultAsync() is not int outlet) return Results.NotFound();
            // Behind the same lock as the front desk's answer, so it can't be confirmed at the same moment.
            await using var tx = await db.Database.BeginTransactionAsync();
            await Rooms.LockAsync(db, outlet);
            var n = await db.HotelBookings.Where(b => b.Code == code && b.Status == HotelBookingStatus.Requested).ExecuteUpdateAsync(u => u.SetProperty(b => b.Status, HotelBookingStatus.Cancelled));
            await tx.CommitAsync();
            var v = (await ViewAsync(db, code))!;
            return n == 1 || v.Status == HotelBookingStatus.Cancelled ? Results.Ok(v) : Results.Conflict("The hotel already answered. Please call them to change or cancel.");
        }).RequireRateLimiting(Shop.RateLimit);
    }
}
