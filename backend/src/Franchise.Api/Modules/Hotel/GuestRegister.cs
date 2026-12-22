using System.Text;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Hotel;

/// <param name="IdNumber">Leave out when changing a guest to keep the number already written down (lists only show its last characters).</param>
public record SaveGuest(string Name, string Nationality, string IdType, string? IdNumber, string? Phone = null, string? Address = null, string? TemporaryAddress = null, string? Gender = null,
    DateOnly? BirthDate = null, bool Minor = false, string? VisaNumber = null, DateOnly? VisaExpires = null, string? ComingFrom = null, string? GoingTo = null, string? Purpose = null,
    string? GuardianName = null, string? GuardianRelation = null, string? GuardianPhone = null, bool GuardianAgreed = false);
public record SaveVisitor(string Name, string Phone, string IdType, string IdNumber);
public record SetFnmis(bool Done);
public record ExportRegister(DateOnly From, DateOnly To, bool ForeignOnly = false);

/// <param name="IdNumber">Only the last characters. A manager can look up the whole number, which is written in the audit log.</param>
public record GuestDto(int Id, string Name, string Nationality, string? Gender, DateOnly? BirthDate, bool Minor, string IdType, string IdNumber, string? VisaNumber, DateOnly? VisaExpires,
    string? Address, string? TemporaryAddress, string? Phone, string? ComingFrom, string? GoingTo, string? Purpose, string? GuardianName, string? GuardianRelation, string? GuardianPhone,
    bool GuardianAgreed, DateTimeOffset? FnmisAt, bool Erased);
public record VisitorDto(int Id, string Name, string Phone, string IdType, string IdNumber, DateTimeOffset ArrivedAt, DateTimeOffset? LeftAt);
public record RegisterRow(int StayId, string? Room, DateTimeOffset CheckedInAt, DateTimeOffset? CheckedOutAt, GuestDto Guest);
public record Register(DateOnly From, DateOnly To, int Guests, int Foreign, int FnmisWaiting, IReadOnlyList<RegisterRow> Rows);

/// <summary>
/// The guest register. Nepal: a hotel records every guest with an identity document, their addresses, phone and times, everyone who visits a room, and
/// for under-18s the adult responsible (notice of 26 Mangsir 2083); foreign guests also go in the immigration department's FNMIS, which has no public
/// connection, so the app only keeps track of who has been entered.
/// </summary>
public static class GuestRegister
{
    public static readonly string[] IdTypes = ["Citizenship", "National ID", "Passport", "Driving licence", "Voter ID", "Aadhaar", "Birth certificate", "Other government ID"];

    static IResult Bad(string message) => Rooms.Bad(message);
    static string? Clean(string? s, int max) => Rooms.Clean(s, max);

    /// <summary>Shows only the end of a number, enough to compare with the document.</summary>
    public static string Mask(string id) => id.Length == 0 ? "" : id.Length <= 4 ? new string('•', id.Length) : "••••" + id[^3..];

    public static GuestDto ToDto(StayGuest g) => new(g.Id, g.Name, g.Nationality, g.Gender, g.BirthDate, g.Minor, g.IdType, Mask(g.IdNumber), g.VisaNumber is null ? null : Mask(g.VisaNumber), g.VisaExpires,
        g.Address, g.TemporaryAddress, g.Phone, g.ComingFrom, g.GoingTo, g.Purpose, g.GuardianName, g.GuardianRelation, g.GuardianPhone, g.GuardianAgreed, g.FnmisAt, g.ErasedAt is not null);
    public static VisitorDto ToDto(StayVisitor v) => new(v.Id, v.Name, v.Phone, v.IdType, Mask(v.IdNumber), v.ArrivedAt, v.LeftAt);

    static string? Problem(SaveGuest r, bool isNew, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 80) return "Enter the guest's name as on the document.";
        if (r.Nationality?.Length != 2 || !r.Nationality.All(char.IsAsciiLetterUpper)) return "Pick the guest's nationality.";
        if (!IdTypes.Contains(r.IdType)) return "Pick which identity document they showed.";
        if (isNew ? string.IsNullOrWhiteSpace(r.IdNumber) : r.IdNumber is not null && r.IdNumber.Trim().Length == 0) return "Enter the number on the document.";
        if (r.IdNumber?.Trim().Length > 40) return "That document number is too long.";
        // Indian guests may use an identity card from home; everyone else from abroad travels on a passport.
        if (r.Nationality is not ("NP" or "IN") && r.IdType != "Passport") return "A guest from abroad shows a passport.";
        if (r.Nationality != "NP" && r.IdType == "Citizenship") return "A citizenship certificate is for Nepali guests.";
        if (string.IsNullOrWhiteSpace(r.Address)) return "Enter their permanent address.";
        if (string.IsNullOrWhiteSpace(r.Phone) ? !IsMinor(r, today) : !Stays.PhonePattern().IsMatch(r.Phone.Trim())) return "Enter a phone number for the guest.";
        if (!string.IsNullOrWhiteSpace(r.GuardianPhone) && !Stays.PhonePattern().IsMatch(r.GuardianPhone.Trim())) return "Check the guardian's phone number.";
        if (r.BirthDate > today || r.BirthDate < today.AddYears(-120)) return "Check the date of birth.";
        return null;
    }

    static bool IsMinor(SaveGuest r, DateOnly today) => r.BirthDate is { } b ? b > today.AddYears(-18) : r.Minor;

    static void Fill(StayGuest g, SaveGuest r, DateOnly today)
    {
        (g.Name, g.Nationality, g.IdType, g.Gender) = (r.Name.Trim(), r.Nationality, r.IdType, Clean(r.Gender, 10));
        if (Clean(r.IdNumber, 40) is { } id) g.IdNumber = id;
        if (Clean(r.VisaNumber, 40) is { } visa) g.VisaNumber = visa;
        (g.BirthDate, g.Minor, g.VisaExpires, g.Phone) = (r.BirthDate, IsMinor(r, today), r.VisaExpires, Clean(r.Phone, 20));
        (g.Address, g.TemporaryAddress, g.ComingFrom, g.GoingTo, g.Purpose) = (Clean(r.Address, 200), Clean(r.TemporaryAddress, 200), Clean(r.ComingFrom, 80), Clean(r.GoingTo, 80), Clean(r.Purpose, 80));
        (g.GuardianName, g.GuardianRelation, g.GuardianPhone, g.GuardianAgreed) = (Clean(r.GuardianName, 80), Clean(r.GuardianRelation, 40), Clean(r.GuardianPhone, 20), r.GuardianAgreed);
    }

    static DateOnly TodayOf(Outlet o, TimeProvider clock) => Pos.Today(Countries.Get(o.CountryCode), clock.GetUtcNow());

    /// <summary>Everyone who checked in between two days, or was already staying then.</summary>
    static async Task<List<(Stay Stay, string? Room, StayGuest Guest)>> RowsAsync(AppDb db, Outlet o, DateOnly from, DateOnly to, bool foreignOnly, bool waitingOnly)
    {
        var c = Countries.Get(o.CountryCode);
        var (start, end) = (Pos.DayBounds(c, from).Start, Pos.DayBounds(c, to).End);
        var rows = await (from g in db.StayGuests join s in db.Stays on g.StayId equals s.Id
            where s.OutletId == o.Id && s.CheckedInAt != null && (waitingOnly || s.CheckedInAt < end && (s.CheckedOutAt == null || s.CheckedOutAt >= start))
                && (!foreignOnly && !waitingOnly || g.Nationality != "NP") && (!waitingOnly || g.FnmisAt == null && g.ErasedAt == null)
            orderby s.CheckedInAt descending, g.Id
            select new { s, g, Room = db.Rooms.Where(r => r.Id == s.RoomId).Select(r => r.Name).FirstOrDefault() }).Take(5000).ToListAsync();
        return rows.Select(x => (x.s, (string?)x.Room, x.g)).ToList();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/hotel").WithTags("Guest register").ForOutlet(Roles.HotelRoles);
        var manager = app.MapGroup("/api/outlets/{outletId:int}/hotel").WithTags("Guest register").ForOutlet(Roles.Manager);

        g.MapPost("/stays/{id:int}/guests", async (int outletId, int id, SaveGuest req, AppDb db, HttpContext http, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var s = await db.Stays.Include(x => x.Guests).SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (o is null || s is null) return Results.NotFound();
            if (s.Status is not (StayStatus.Booked or StayStatus.InHouse)) return Results.Conflict("This stay is over.");
            var today = TodayOf(o, clock);
            if (Problem(req, true, today) is { } error) return Bad(error);
            if (s.Guests.Count >= 40) return Bad("That's too many guests for one room.");
            var guest = new StayGuest { StayId = id, OutletId = outletId, Name = "", Nationality = "", IdType = "", IdNumber = "", AddedAt = clock.GetUtcNow(), AddedByUserId = http.User.UserId() };
            Fill(guest, req, today);
            // Someone new in the room: the adults sign again.
            if (!guest.Minor && s.Guests.Any(x => !x.Minor)) s.ConsentAt = null;
            db.StayGuests.Add(guest);
            await db.SaveChangesAsync();
            http.AuditNote($"stay {id}, guest {guest.Id}");
            return Results.Created($"/api/outlets/{outletId}/hotel/guests/{guest.Id}", ToDto(guest));
        });

        g.MapPut("/guests/{guestId:int}", async (int outletId, int guestId, SaveGuest req, AppDb db, HttpContext http, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var guest = await db.StayGuests.SingleOrDefaultAsync(x => x.Id == guestId && x.OutletId == outletId);
            if (o is null || guest is null) return Results.NotFound();
            if (guest.ErasedAt is not null) return Results.Conflict("This guest's details were removed.");
            // Once they've left, the register is a record: only a manager corrects it.
            var over = await db.Stays.AnyAsync(s => s.Id == guest.StayId && s.Status != StayStatus.Booked && s.Status != StayStatus.InHouse);
            if (over && !http.User.CanUseOutlet(outletId, Roles.Manager)) return Results.Forbid();
            var today = TodayOf(o, clock);
            if (Problem(req, false, today) is { } error) return Bad(error);
            Fill(guest, req, today);
            await db.SaveChangesAsync();
            http.AuditNote($"guest {guestId}{(over ? ", after they left" : "")}");
            return Results.Ok(ToDto(guest));
        });

        // Only before check-in: afterwards the register keeps everyone who stayed.
        g.MapDelete("/guests/{guestId:int}", async (int outletId, int guestId, AppDb db) =>
        {
            var guest = await db.StayGuests.SingleOrDefaultAsync(x => x.Id == guestId && x.OutletId == outletId);
            if (guest is null) return Results.NotFound();
            if (!await db.Stays.AnyAsync(s => s.Id == guest.StayId && s.Status == StayStatus.Booked)) return Results.Conflict("Guests who have checked in stay in the register.");
            db.StayGuests.Remove(guest);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // POST, so every look at a whole document number is in the audit log.
        manager.MapPost("/guests/{guestId:int}/document", async (int outletId, int guestId, AppDb db, HttpContext http) =>
        {
            var guest = await db.StayGuests.SingleOrDefaultAsync(x => x.Id == guestId && x.OutletId == outletId);
            if (guest is null) return Results.NotFound();
            http.AuditNote($"guest {guestId}");
            return Results.Ok(new { guest.IdType, guest.IdNumber, guest.VisaNumber });
        });

        g.MapPut("/guests/{guestId:int}/fnmis", async (int outletId, int guestId, SetFnmis req, AppDb db, HttpContext http, TimeProvider clock) =>
        {
            var guest = await db.StayGuests.SingleOrDefaultAsync(x => x.Id == guestId && x.OutletId == outletId);
            if (guest is null) return Results.NotFound();
            if (guest.Nationality == "NP") return Bad("Only foreign guests go in FNMIS.");
            guest.FnmisAt = req.Done ? guest.FnmisAt ?? clock.GetUtcNow() : null;
            await db.SaveChangesAsync();
            http.AuditNote($"guest {guestId} {(req.Done ? "entered in FNMIS" : "not in FNMIS")}");
            return Results.Ok(ToDto(guest));
        });

        manager.MapPost("/guests/{guestId:int}/erase", async (int outletId, int guestId, AppDb db, HttpContext http, TimeProvider clock) =>
        {
            var guest = await db.StayGuests.SingleOrDefaultAsync(x => x.Id == guestId && x.OutletId == outletId);
            if (guest is null) return Results.NotFound();
            if (await db.Stays.AnyAsync(s => s.Id == guest.StayId && (s.Status == StayStatus.InHouse || s.Status == StayStatus.Booked))) return Results.Conflict("They haven't left yet.");
            if (guest.Nationality != "NP" && guest.FnmisAt is null && guest.ErasedAt is null) return Results.Conflict("Enter this guest in FNMIS and mark it done first.");
            (guest.Name, guest.IdNumber, guest.VisaNumber, guest.VisaExpires, guest.BirthDate, guest.Gender, guest.Phone) = ("Removed", "", null, null, null, null, null);
            (guest.Address, guest.TemporaryAddress, guest.ComingFrom, guest.GoingTo, guest.Purpose) = (null, null, null, null, null);
            (guest.GuardianName, guest.GuardianRelation, guest.GuardianPhone, guest.ErasedAt) = (null, null, null, clock.GetUtcNow());
            await db.SaveChangesAsync();
            http.AuditNote($"guest {guestId}");
            return Results.Ok(ToDto(guest));
        });

        g.MapPost("/stays/{id:int}/visitors", async (int outletId, int id, SaveVisitor req, AppDb db, TimeProvider clock) =>
        {
            if (!await db.Stays.AnyAsync(s => s.Id == id && s.OutletId == outletId)) return Results.NotFound();
            if (!await db.Stays.AnyAsync(s => s.Id == id && s.Status == StayStatus.InHouse)) return Results.Conflict("There are no guests in this room now.");
            if (Clean(req.Name, 80) is not { } name || !Stays.PhonePattern().IsMatch(req.Phone?.Trim() ?? "") || !IdTypes.Contains(req.IdType) || Clean(req.IdNumber, 40) is not { } number)
                return Bad("Record the visitor's name, phone number and identity document.");
            var v = new StayVisitor { StayId = id, OutletId = outletId, Name = name, Phone = req.Phone!.Trim(), IdType = req.IdType, IdNumber = number, ArrivedAt = clock.GetUtcNow() };
            db.StayVisitors.Add(v);
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(v));
        });

        g.MapPost("/visitors/{visitorId:int}/left", async (int outletId, int visitorId, AppDb db, TimeProvider clock) =>
        {
            var v = await db.StayVisitors.SingleOrDefaultAsync(x => x.Id == visitorId && x.OutletId == outletId);
            if (v is null) return Results.NotFound();
            v.LeftAt ??= clock.GetUtcNow();
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(v));
        });

        static string? Range(DateOnly from, DateOnly to) => from.Year < 2000 || to.Year > 2100 ? "Pick the first and last date." : to < from ? "The end date is before the start date." : to.DayNumber - from.DayNumber > 400 ? "Pick up to 13 months." : null;

        g.MapGet("/register", async (int outletId, DateOnly? from, DateOnly? to, bool? foreign, bool? waiting, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var today = TodayOf(o, clock);
            var (f, t) = (from ?? today, to ?? today);
            if (Range(f, t) is { } error) return Bad(error);
            var rows = await RowsAsync(db, o, f, t, foreign == true, waiting == true);
            return Results.Ok(new Register(f, t, rows.Count, rows.Count(r => r.Guest.Nationality != "NP"), rows.Count(r => r.Guest.Nationality != "NP" && r.Guest.FnmisAt is null && r.Guest.ErasedAt is null),
                rows.Select(r => new RegisterRow(r.Stay.Id, r.Room, r.Stay.CheckedInAt!.Value, r.Stay.CheckedOutAt, ToDto(r.Guest))).ToList()));
        });

        // The whole register with document numbers, for the police or immigration when they ask. POST, so it's in the audit log.
        manager.MapPost("/register/export", async (int outletId, ExportRegister req, AppDb db, HttpContext http) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (Range(req.From, req.To) is { } error) return Bad(error);
            var tz = TimeZoneInfo.FindSystemTimeZoneById(Countries.Get(o.CountryCode).TimeZone);
            string At(DateTimeOffset? at) => at is { } v ? TimeZoneInfo.ConvertTime(v, tz).ToString("yyyy-MM-dd HH:mm") : "";
            var rows = await RowsAsync(db, o, req.From, req.To, req.ForeignOnly, false);
            var sb = new StringBuilder("Room,Checked in,Checked out,Name,Nationality,Gender,Date of birth,Under 18,Document,Document number,Visa number,Visa expires,Permanent address,Temporary address,Phone,Coming from,Going to,Purpose,Guardian,Relation,Guardian's phone,Entered in FNMIS\r\n");
            foreach (var (s, room, x) in rows)
                sb.Append(string.Join(',', new[] { room, At(s.CheckedInAt), At(s.CheckedOutAt), x.Name, x.Nationality, x.Gender, $"{x.BirthDate:yyyy-MM-dd}", x.Minor ? "Yes" : "", x.IdType, x.IdNumber, x.VisaNumber,
                    $"{x.VisaExpires:yyyy-MM-dd}", x.Address, x.TemporaryAddress, x.Phone, x.ComingFrom, x.GoingTo, x.Purpose, x.GuardianName, x.GuardianRelation, x.GuardianPhone,
                    x.Nationality == "NP" ? "" : x.FnmisAt is null ? "No" : At(x.FnmisAt) }.Select(TaxBooks.Cell))).Append("\r\n");
            http.AuditNote($"{rows.Count} guests, {req.From:yyyy-MM-dd} to {req.To:yyyy-MM-dd}");
            return Results.File([.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(sb.ToString())], "text/csv", $"guest-register-{req.From:yyyy-MM-dd}-to-{req.To:yyyy-MM-dd}.csv");
        });
    }

    // ---- When a customer asks what's kept about them (Admin, Your data) ----

    public static async Task<object> CollectAsync(AppDb db, IReadOnlyList<int> outletIds, string phone)
    {
        var like = "%" + phone;
        return new
        {
            stays = await db.Stays.Where(s => outletIds.Contains(s.OutletId) && s.Phone != null && EF.Functions.Like(s.Phone, like))
                .Select(s => new { s.Arrive, s.Depart, s.Status, s.GuestName, s.Phone, s.Email, s.Source, s.Note }).ToListAsync(),
            register = await db.StayGuests.Where(g => outletIds.Contains(g.OutletId) && g.Phone != null && EF.Functions.Like(g.Phone, like))
                .Select(g => new { g.AddedAt, g.Name, g.Nationality, g.Gender, g.BirthDate, g.IdType, g.IdNumber, g.VisaNumber, g.VisaExpires, g.Address, g.TemporaryAddress, g.Phone, g.ComingFrom, g.GoingTo, g.Purpose }).ToListAsync(),
            services = await db.HotelBookings.Where(b => outletIds.Contains(b.OutletId) && b.Phone != null && EF.Functions.Like(b.Phone, like))
                .Select(b => new { b.StartAt, b.Status, b.Name, b.Phone, b.Email, b.People, b.Amount, b.Note }).ToListAsync(),
            visits = await db.StayVisitors.Where(v => outletIds.Contains(v.OutletId) && EF.Functions.Like(v.Phone, like)).Select(v => new { v.ArrivedAt, v.LeftAt, v.Name, v.IdType, v.IdNumber }).ToListAsync(),
        };
    }

    public static async Task<bool> StayingAsync(AppDb db, IReadOnlyList<int> outletIds, string phone)
    {
        var like = "%" + phone;
        return await db.HotelBookings.AnyAsync(b => outletIds.Contains(b.OutletId) && b.Phone != null && EF.Functions.Like(b.Phone, like) && (b.Status == HotelBookingStatus.Requested || b.Status == HotelBookingStatus.Confirmed))
            || await db.Stays.AnyAsync(s => outletIds.Contains(s.OutletId) && s.Phone != null && EF.Functions.Like(s.Phone, like) && (s.Status == StayStatus.Booked || s.Status == StayStatus.InHouse));
    }

    /// <summary>Clears the person from old bookings. The register itself stays, because hotels must keep it; a manager removes a guest from it one at a time.</summary>
    public static async Task<int> ForgetAsync(AppDb db, IReadOnlyList<int> outletIds, string phone, string gone)
    {
        var like = "%" + phone;
        var services = await db.HotelBookings.Where(b => outletIds.Contains(b.OutletId) && b.Phone != null && EF.Functions.Like(b.Phone, like))
            .ExecuteUpdateAsync(u => u.SetProperty(b => b.Name, gone).SetProperty(b => b.Phone, (string?)null).SetProperty(b => b.Email, (string?)null).SetProperty(b => b.Note, (string?)null));
        return services + await db.Stays.Where(s => outletIds.Contains(s.OutletId) && s.Phone != null && EF.Functions.Like(s.Phone, like))
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.GuestName, gone).SetProperty(s => s.Phone, (string?)null).SetProperty(s => s.Email, (string?)null).SetProperty(s => s.Note, (string?)null));
    }
}
