using System.Text.RegularExpressions;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Hotel;

public record ServiceDto(int Id, ServiceKind Kind, string Name, string? Description, decimal Price, ServicePer Per, int? Capacity, bool Exclusive, int Minutes, IReadOnlyList<string> Times,
    int NoticeHours, bool Online, bool Active, string? Partner, string? LicenceNo);
public record SaveService(ServiceKind Kind, string Name, decimal Price, ServicePer Per, string? Description = null, int? Capacity = null, bool Exclusive = false, int Minutes = 60,
    List<string>? Times = null, int NoticeHours = 0, bool Online = false, bool Active = true, string? Partner = null, string? LicenceNo = null);
/// <param name="Missing">What the law wants shown to online customers and this hotel hasn't filled in yet.</param>
public record OnlineSettings(bool On, string? Terms, IReadOnlyList<string> Missing, string Link);
public record SaveOnline(bool On, string? Terms);

/// <summary>What the hotel books for guests besides rooms: trips, treks, halls, airport cars, spa.</summary>
public static partial class HotelServices
{
    const int MaxMinutes = 30 * 24 * 60;

    [GeneratedRegex("^([01][0-9]|2[0-3]):[0-5][0-9]$")] internal static partial Regex Clock();

    /// <summary>Nepal: arranging tours or treks for a fee needs a travel or trekking agency licence, and hotels have no exemption (Tourism Act 2035, sections 2 and 3).</summary>
    public static bool NeedsLicence(ServiceKind k) => k is ServiceKind.Trip or ServiceKind.Trek;

    public static ServiceDto ToDto(HotelService s) => new(s.Id, s.Kind, s.Name, s.Description, s.Price, s.Per, s.Capacity, s.Exclusive, s.Minutes, TimesOf(s), s.NoticeHours, s.Online, s.Active, s.Partner, s.LicenceNo);

    public static string[] TimesOf(HotelService s) => s.Times?.Split(',') ?? [];

    /// <summary>What an online seller in Nepal must show before anyone orders (E-Commerce Act 2081): who they are, where, how to reach them, their tax number, and the terms.</summary>
    public static List<string> MissingForOnline(Outlet o)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(o.LegalName)) missing.Add("the registered business name");
        if (string.IsNullOrWhiteSpace(o.Address)) missing.Add("the address");
        if (string.IsNullOrWhiteSpace(o.Phone)) missing.Add("a phone number");
        if (string.IsNullOrWhiteSpace(o.TaxRegistration)) missing.Add($"the {Countries.Get(o.CountryCode).TaxRegistrationLabel}");
        if (string.IsNullOrWhiteSpace(o.HotelTerms)) missing.Add("the cancellation terms");
        return missing;
    }

    /// <summary>Whether guests see this hotel on the website.</summary>
    public static bool Listed(Outlet o) => o.Hotel && o.HotelOnline && MissingForOnline(o).Count == 0;

    static OnlineSettings Online(Outlet o, IConfiguration cfg) => new(o.HotelOnline, o.HotelTerms, MissingForOnline(o), $"{Hosting.CurrentRestaurant.SiteUrl(cfg)}/hotel/{o.Id}");

    static string? Problem(SaveService r)
    {
        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 60) return "Give it a name of up to 60 characters.";
        if (!Enum.IsDefined(r.Kind) || !Enum.IsDefined(r.Per)) return "Pick what kind of service it is and how it's priced.";
        if (r.Price is < 0 or > 1_000_000) return "Enter the price, VAT included. Use 0 for something free.";
        if (r.Capacity is < 1 or > 5000) return "Enter how many people it takes, 1 to 5000, or leave it empty.";
        if (r.Per != ServicePer.Hour && r.Minutes is < 5 or > MaxMinutes) return "Enter how long it takes, from 5 minutes to 30 days.";
        if (r.Times is { Count: > 12 } || r.Times?.Any(t => !Clock().IsMatch(t ?? "")) == true) return "Enter the start times like 06:00, up to 12 of them.";
        if (r.NoticeHours is < 0 or > 720) return "Enter how many hours ahead guests must ask, up to 720.";
        if (NeedsLicence(r.Kind) && string.IsNullOrWhiteSpace(r.LicenceNo))
            return r.Kind == ServiceKind.Trek ? "Selling a trek in Nepal needs a trekking agency licence. Enter your own licence number, or the licensed agency that runs it and theirs."
                : "Selling a trip in Nepal needs a travel agency licence. Enter your own licence number, or the licensed agency that runs it and theirs.";
        return null;
    }

    static void Fill(HotelService s, SaveService r)
    {
        (s.Kind, s.Name, s.Description, s.Price, s.Per) = (r.Kind, r.Name.Trim(), Rooms.Clean(r.Description, 600), Math.Round(r.Price, 2, MidpointRounding.AwayFromZero), r.Per);
        (s.Capacity, s.Exclusive, s.Minutes, s.NoticeHours) = (r.Capacity, r.Exclusive, r.Per == ServicePer.Hour ? 60 : r.Minutes, r.NoticeHours);
        s.Times = r.Times is { Count: > 0 } t ? string.Join(',', t.Distinct().Order()) : null;
        (s.Online, s.Active, s.Partner, s.LicenceNo) = (r.Online, r.Active, Rooms.Clean(r.Partner, 80), Rooms.Clean(r.LicenceNo, 40));
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var desk = app.MapGroup("/api/outlets/{outletId:int}/hotel").WithTags("Hotel").ForOutlet(Roles.HotelRoles);
        var manager = app.MapGroup("/api/outlets/{outletId:int}/hotel").WithTags("Hotel").ForOutlet(Roles.Manager);

        desk.MapGet("/services", async (int outletId, AppDb db) =>
            Results.Ok((await db.HotelServices.Where(s => s.OutletId == outletId).OrderByDescending(s => s.Active).ThenBy(s => s.Kind).ThenBy(s => s.Name).ToListAsync()).Select(ToDto)));

        manager.MapPost("/services", async (int outletId, SaveService req, AppDb db, HttpContext http) =>
        {
            if (await db.Outlets.FindAsync(outletId) is not { } o) return Results.NotFound();
            if (!o.Hotel) return Results.Conflict("A manager must switch the hotel on first.");
            if (Problem(req) is { } error) return Rooms.Bad(error);
            var name = req.Name.Trim();
            if (await db.HotelServices.AnyAsync(s => s.OutletId == outletId && s.Name == name)) return Results.Conflict($"There is already a service {name}.");
            var s = new HotelService { OutletId = outletId, Name = name };
            Fill(s, req);
            db.HotelServices.Add(s);
            await db.SaveChangesAsync();
            http.AuditNote($"{s.Name}, {s.Price}");
            return Results.Created($"/api/outlets/{outletId}/hotel/services/{s.Id}", ToDto(s));
        });

        manager.MapPut("/services/{id:int}", async (int outletId, int id, SaveService req, AppDb db, HttpContext http) =>
        {
            var s = await db.HotelServices.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (s is null) return Results.NotFound();
            if (Problem(req) is { } error) return Rooms.Bad(error);
            var name = req.Name.Trim();
            if (await db.HotelServices.AnyAsync(x => x.OutletId == outletId && x.Name == name && x.Id != id)) return Results.Conflict($"There is already a service {name}.");
            http.AuditNote(s.Price == req.Price ? s.Name : $"{s.Name}: {s.Price} to {req.Price}");
            Fill(s, req);
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(s));
        });

        desk.MapGet("/online", async (int outletId, AppDb db, IConfiguration cfg) => await db.Outlets.FindAsync(outletId) is { } o ? Results.Ok(Online(o, cfg)) : Results.NotFound());

        manager.MapPut("/online", async (int outletId, SaveOnline req, AppDb db, IConfiguration cfg, HttpContext http) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (!o.Hotel) return Results.Conflict("A manager must switch the hotel on first.");
            if (req.Terms?.Trim().Length > 1000) return Rooms.Bad("Keep the cancellation terms under 1000 characters.");
            o.HotelTerms = Rooms.Clean(req.Terms, 1000);
            if (req.On && MissingForOnline(o) is { Count: > 0 } missing) return Rooms.Bad($"Guests who book online must be able to see {string.Join(", ", missing)}. Fill that in first.");
            o.HotelOnline = req.On;
            http.AuditNote($"online booking {(req.On ? "on" : "off")}");
            await db.SaveChangesAsync();
            return Results.Ok(Online(o, cfg));
        });
    }
}
