using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Workforce;

public record SaveSensor(string Name, string Kind, decimal? MinC, decimal? MaxC, bool Device, bool Active = true);
public record SensorCreated(int Id, string? DeviceKey);
public record LogTemp(int SensorId, decimal Celsius, string? Note);
public record DeviceTemp(decimal Celsius, DateTimeOffset? At);
public record TempPoint(DateTimeOffset At, decimal Celsius, bool OutOfRange);
public record TempSensorDto(int Id, string Name, string Kind, decimal MinC, decimal MaxC, bool Device, bool Active, TempPoint? Last, string Status,
    int ChecksToday, int AlarmsToday, IReadOnlyList<TempPoint> Series);
public record TempAlarmDto(long Id, int SensorId, string Sensor, DateTimeOffset At, decimal Celsius, decimal MinC, decimal MaxC, string Source, string? By, string? Note);
public record OutletTemps(IReadOnlyList<TempSensorDto> Sensors, IReadOnlyList<TempAlarmDto> Alarms, int InAlarm, int Due, int ChecksToday,
    int LogEveryHours, IReadOnlyList<string> Kinds);

/// <summary>
/// HACCP cold chain: fridges, freezers and hot-holding units, read by a cheap Wi-Fi sensor (an ESP32 with a DS18B20 posting to /api/iot/temps)
/// or logged by hand on the phone. A reading outside the unit's safe range alarms the outlet's managers by push. Ranges and the 4-hourly
/// manual check are common defaults (cold food at 5°C or below, frozen at -15°C or below, hot holding at 63°C or above); set them per unit.
/// </summary>
public static class FoodSafety
{
    public const string RateLimit = "iot";
    public const int LogEveryHours = 4;
    public const int StaleMinutes = 30;
    public const int SeriesPoints = 96;
    static readonly TimeSpan AlarmGap = TimeSpan.FromMinutes(30);
    public static readonly IReadOnlyDictionary<string, (decimal Min, decimal Max)> Kinds = new Dictionary<string, (decimal, decimal)>
    {
        ["Fridge"] = (0, 5), ["WalkIn"] = (0, 5), ["Freezer"] = (-25, -15), ["HotHold"] = (63, 90),
    };

    static IResult Problem(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["temps"] = [message] });

    public static string Hash(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    static string NewKey() => "ngt_" + Selling.TableQr.NewToken() + Selling.TableQr.NewToken();

    public static bool OutOfRange(TempSensor s, decimal c) => c < s.MinC || c > s.MaxC;

    static string? Validate(SaveSensor r) =>
        string.IsNullOrWhiteSpace(r.Name) ? "Give the unit a name, like Walk-in chiller."
        : r.Kind is null || !Kinds.ContainsKey(r.Kind) ? "Choose fridge, walk-in, freezer or hot holding."
        : (r.MinC ?? Kinds[r.Kind].Min) >= (r.MaxC ?? Kinds[r.Kind].Max) ? "The lowest safe temperature must be below the highest."
        : r.MinC is < -50 or > 120 || r.MaxC is < -50 or > 120 ? "Temperatures must be between -50 and 120 °C."
        : null;

    /// <summary>Saves a reading and alarms the managers when it is out of range: at once for a hand log, after two in a row from a device.</summary>
    public static async Task<TempReading> RecordAsync(AppDb db, Platform.AlertSender alerts, TempSensor s, decimal c, DateTimeOffset at, string source,
        int? userId, string? note, DateTimeOffset now)
    {
        var r = new TempReading { SensorId = s.Id, OutletId = s.OutletId, At = at, Celsius = Math.Round(c, 1), Source = source, UserId = userId, Note = note, OutOfRange = OutOfRange(s, c) };
        var prevOut = source == "device" && await db.TempReadings.Where(x => x.SensorId == s.Id && x.At < at).OrderByDescending(x => x.At)
            .Select(x => (bool?)x.OutOfRange).FirstOrDefaultAsync() == true;
        db.TempReadings.Add(r);
        var alarm = r.OutOfRange && (source == "manual" || prevOut) && (s.LastAlarmAt is null || now - s.LastAlarmAt >= AlarmGap);
        if (alarm) s.LastAlarmAt = now;
        await db.SaveChangesAsync();
        if (alarm)
            await alerts.ManagersAsync(s.OutletId, $"{s.Name} is at {r.Celsius:0.#} °C",
                $"Safe range is {s.MinC:0.#} to {s.MaxC:0.#} °C. Check the door and move food if it stays out of range.", "/rota");
        return r;
    }

    static DateTimeOffset DayStart(Outlet o, DateTimeOffset now)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(Countries.Get(o.CountryCode).TimeZone);
        var d = TimeZoneInfo.ConvertTime(now, tz).Date;
        return new DateTimeOffset(d, tz.GetUtcOffset(d)).ToUniversalTime();
    }

    public static async Task<OutletTemps> BuildAsync(AppDb db, Outlet o, DateTimeOffset now)
    {
        var sensors = await db.TempSensors.Where(s => s.OutletId == o.Id).OrderBy(s => !s.Active).ThenBy(s => s.Name).ToListAsync();
        var ids = sensors.Select(s => s.Id).ToList();
        var since = now.AddHours(-24);
        var day = DayStart(o, now);
        var readings = await db.TempReadings.Where(r => ids.Contains(r.SensorId) && r.At >= (since < day ? since : day)).OrderBy(r => r.At).ToListAsync();
        var last = await db.TempReadings.Where(r => ids.Contains(r.SensorId)).GroupBy(r => r.SensorId)
            .Select(g => g.OrderByDescending(r => r.At).First()).ToListAsync();
        var dtos = sensors.Select(s =>
        {
            var mine = readings.Where(r => r.SensorId == s.Id).ToList();
            var l = last.FirstOrDefault(r => r.SensorId == s.Id);
            var device = s.DeviceKeyHash is not null;
            var status = !s.Active ? "off"
                : l is null ? "none"
                : l.OutOfRange ? "alarm"
                : device && now - l.At > TimeSpan.FromMinutes(StaleMinutes) ? "stale"
                : !device && now - l.At > TimeSpan.FromHours(LogEveryHours) ? "due"
                : "ok";
            var day24 = mine.Where(r => r.At >= since).ToList();
            var step = Math.Max(1, (int)Math.Ceiling(day24.Count / (double)SeriesPoints));
            var series = day24.Where((r, i) => i % step == 0 || r.OutOfRange || i == day24.Count - 1).Select(r => new TempPoint(r.At, r.Celsius, r.OutOfRange)).ToList();
            return new TempSensorDto(s.Id, s.Name, s.Kind, s.MinC, s.MaxC, device, s.Active, l is null ? null : new TempPoint(l.At, l.Celsius, l.OutOfRange), status,
                mine.Count(r => r.At >= day && r.Source == "manual"), mine.Count(r => r.At >= day && r.OutOfRange), series);
        }).ToList();
        var alarmRows = await db.TempReadings.Where(r => r.OutletId == o.Id && r.OutOfRange && r.At >= now.AddDays(-7)).OrderByDescending(r => r.At).Take(30).ToListAsync();
        var userIds = alarmRows.Select(r => r.UserId ?? 0).Distinct().ToList();
        var users = await db.Users.Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
        var byId = sensors.ToDictionary(s => s.Id);
        var alarms = alarmRows.Where(r => byId.ContainsKey(r.SensorId)).Select(r => new TempAlarmDto(r.Id, r.SensorId, byId[r.SensorId].Name, r.At, r.Celsius,
            byId[r.SensorId].MinC, byId[r.SensorId].MaxC, r.Source, r.UserId is int u ? users.GetValueOrDefault(u) : null, r.Note)).ToList();
        return new OutletTemps(dtos, alarms, dtos.Count(d => d.Status == "alarm"), dtos.Count(d => d.Status is "due" or "stale" or "none"),
            dtos.Sum(d => d.ChecksToday), LogEveryHours, Kinds.Keys.ToList());
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/temps").WithTags("Food safety").ForOutlet(Roles.Manager, Roles.Cook, Roles.Cashier);

        g.MapGet("/", async (int outletId, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            return o is null ? Results.NotFound() : Results.Ok(await BuildAsync(db, o, clock.GetUtcNow()));
        });

        g.MapPost("/readings", async (int outletId, LogTemp req, AppDb db, ClaimsPrincipal user, TimeProvider clock, Platform.AlertSender alerts) =>
        {
            var s = await db.TempSensors.SingleOrDefaultAsync(x => x.Id == req.SensorId && x.OutletId == outletId && x.Active);
            if (s is null) return Results.NotFound();
            if (req.Celsius is < -50 or > 120) return Problem("That temperature doesn't look right. Check the probe.");
            var note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim()[..Math.Min(300, req.Note.Trim().Length)];
            if (OutOfRange(s, req.Celsius) && note is null)
                return Problem($"{req.Celsius:0.#} °C is outside {s.MinC:0.#} to {s.MaxC:0.#} °C. Say what you did about it, like moved food or called for repair.");
            var now = clock.GetUtcNow();
            var r = await RecordAsync(db, alerts, s, req.Celsius, now, "manual", user.UserId(), note, now);
            return Results.Created($"/api/outlets/{outletId}/temps", new { r.Id, r.OutOfRange });
        });

        var m = g.MapGroup("/sensors").ForOutlet(Roles.Manager);

        m.MapPost("/", async (int outletId, SaveSensor req, AppDb db, TimeProvider clock) =>
        {
            if (Validate(req) is { } p) return Problem(p);
            var key = req.Device ? NewKey() : null;
            var s = new TempSensor
            {
                OutletId = outletId, Name = req.Name.Trim()[..Math.Min(60, req.Name.Trim().Length)], Kind = req.Kind, MinC = req.MinC ?? Kinds[req.Kind].Min,
                MaxC = req.MaxC ?? Kinds[req.Kind].Max, DeviceKeyHash = key is null ? null : Hash(key), Active = true, CreatedAt = clock.GetUtcNow(),
            };
            db.TempSensors.Add(s);
            await db.SaveChangesAsync();
            return Results.Ok(new SensorCreated(s.Id, key));
        });

        m.MapPut("/{id:int}", async (int outletId, int id, SaveSensor req, AppDb db) =>
        {
            var s = await db.TempSensors.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (s is null) return Results.NotFound();
            if (Validate(req) is { } p) return Problem(p);
            s.Name = req.Name.Trim()[..Math.Min(60, req.Name.Trim().Length)]; s.Kind = req.Kind; s.Active = req.Active;
            s.MinC = req.MinC ?? Kinds[req.Kind].Min; s.MaxC = req.MaxC ?? Kinds[req.Kind].Max;
            string? key = null;
            if (!req.Device) s.DeviceKeyHash = null;
            else if (s.DeviceKeyHash is null) { key = NewKey(); s.DeviceKeyHash = Hash(key); }
            await db.SaveChangesAsync();
            return Results.Ok(new SensorCreated(s.Id, key));
        });

        // A new device key; the old one stops working at once.
        m.MapPost("/{id:int}/key", async (int outletId, int id, AppDb db) =>
        {
            var s = await db.TempSensors.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (s is null) return Results.NotFound();
            var key = NewKey();
            s.DeviceKeyHash = Hash(key);
            await db.SaveChangesAsync();
            return Results.Ok(new SensorCreated(s.Id, key));
        });

        // Sensors post here with their key. At may be sent for readings buffered while Wi-Fi was down (up to a day old).
        app.MapPost("/api/iot/temps", async (DeviceTemp req, HttpRequest http, AppDb db, TimeProvider clock, Platform.AlertSender alerts) =>
        {
            var key = http.Headers["X-Device-Key"].ToString();
            if (string.IsNullOrEmpty(key) || key.Length > 100) return Results.Unauthorized();
            var hash = Hash(key);
            var s = await db.TempSensors.SingleOrDefaultAsync(x => x.DeviceKeyHash == hash);
            if (s is null) return Results.Unauthorized();
            if (!s.Active) return Results.Ok(new { ok = false, message = "This unit is switched off." });
            if (req.Celsius is < -50 or > 120) return Results.BadRequest(new { message = "Reading out of the sensor's range." });
            var now = clock.GetUtcNow();
            var at = req.At is { } a && a <= now && a >= now.AddDays(-1) ? a.ToUniversalTime() : now;
            var r = await RecordAsync(db, alerts, s, req.Celsius, at, "device", null, null, now);
            return Results.Ok(new { ok = true, r.OutOfRange, s.MinC, s.MaxC });
        }).WithTags("Food safety").AllowAnonymous().RequireRateLimiting(RateLimit);
    }
}
