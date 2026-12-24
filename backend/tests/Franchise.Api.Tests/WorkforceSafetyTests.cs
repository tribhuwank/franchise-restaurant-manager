using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Franchise.Api.Tests;

[Collection("db")]
public class WorkforceSafetyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    static DateOnly KathmanduToday() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu")).DateTime);

    async Task<int> UserId(HttpClient manager, string username) =>
        (await manager.GetFromJsonAsync<List<JsonElement>>("/api/users", Json))!.Single(u => u.GetProperty("username").GetString() == username).GetProperty("id").GetInt32();

    [Fact]
    public async Task A_cook_offers_a_shift_a_colleague_takes_it_and_the_manager_approves_it_onto_the_rota()
    {
        var manager = await factory.As("thamel.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        (await manager.PostAsJsonAsync("/api/devices", new { token = "ExponentPushToken[thamel-manager-swap]", platform = "android" }, Json)).EnsureSuccessStatusCode();
        (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/staff", new { name = "Asha Gurung", role = "Cook", hourlyRate = 200 }, Json)).EnsureSuccessStatusCode();
        var staff = (await manager.GetFromJsonAsync<List<StaffDto>>($"/api/outlets/{outlet}/staff", Json))!;
        var cookStaff = staff.First(s => s.Role == "Cook" && s.Name != "Asha Gurung");
        var asha = staff.Single(s => s.Name == "Asha Gurung");
        var cashierStaff = staff.Single(s => s.Role == "Cashier");
        foreach (var (s, user) in new[] { (cookStaff, "thamel.cook"), (asha, "thamel.rider") })
            (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/staff/{s.Id}",
                new { name = s.Name, role = s.Role, hourlyRate = s.HourlyRate, inContributions = true, userId = await UserId(manager, user) }, Json)).EnsureSuccessStatusCode();

        var day = KathmanduToday().AddDays(3);
        var created = await manager.PostAsJsonAsync($"/api/outlets/{outlet}/rota/shifts", new { staffId = cookStaff.Id, date = day, start = "10:00", end = "18:00", breakMinutes = 30 }, Json);
        created.EnsureSuccessStatusCode();
        var cook = await factory.As("thamel.cook");
        Assert.Empty((await cook.GetFromJsonAsync<MySwaps>("/api/me/swaps", Json))!.Shifts); // not published yet
        (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/rota/publish", new { week = day }, Json)).EnsureSuccessStatusCode();

        var mine = (await cook.GetFromJsonAsync<MySwaps>("/api/me/swaps", Json))!;
        var shift = Assert.Single(mine.Shifts);
        (await cook.PostAsJsonAsync("/api/me/swaps", new { rotaShiftId = shift.Id, note = "Family wedding" }, Json)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await cook.PostAsJsonAsync("/api/me/swaps", new { rotaShiftId = shift.Id }, Json)).StatusCode);

        // The cashier has no staff link and a different role; Asha (a cook) can take it.
        var cashier = await factory.As("thamel.cashier");
        Assert.Empty((await cashier.GetFromJsonAsync<MySwaps>("/api/me/swaps", Json))!.Open);
        var other = await factory.As("thamel.rider");
        var open = Assert.Single((await other.GetFromJsonAsync<MySwaps>("/api/me/swaps", Json))!.Open);
        Assert.True(open.CanTake);
        Assert.Equal("Family wedding", open.Note);
        Assert.Equal(HttpStatusCode.BadRequest, (await cook.PostAsync($"/api/me/swaps/{open.Id}/take", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await other.PostAsync($"/api/me/swaps/{open.Id}/take", null)).StatusCode);
        Assert.Contains(factory.Alerts.To("ExponentPushToken[thamel-manager-swap]"), a => a.Text.Contains("Shift swap to approve") && a.Text.Contains("Asha Gurung"));

        // Nothing moves until the manager approves.
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.GetAsync($"/api/outlets/{outlet}/swaps")).StatusCode);
        var queue = (await manager.GetFromJsonAsync<OutletSwaps>($"/api/outlets/{outlet}/swaps", Json))!;
        var waiting = Assert.Single(queue.Waiting);
        Assert.Equal("Asha Gurung", waiting.TakenBy);
        var ok = await manager.PostAsJsonAsync($"/api/outlets/{outlet}/swaps/{waiting.Id}/approve", new { }, Json);
        ok.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/swaps/{waiting.Id}/decline", new { }, Json)).StatusCode);
        var rota = (await manager.GetFromJsonAsync<JsonElement>($"/api/outlets/{outlet}/rota?week={day:yyyy-MM-dd}", Json));
        var moved = rota.GetProperty("shifts").EnumerateArray().Single(s => s.GetProperty("id").GetInt32() == shift.Id);
        Assert.Equal(asha.Id, moved.GetProperty("staffId").GetInt32());
        Assert.Empty((await cook.GetFromJsonAsync<MySwaps>("/api/me/swaps", Json))!.Shifts);
        Assert.Equal("Approved", Assert.Single((await cook.GetFromJsonAsync<MySwaps>("/api/me/swaps", Json))!.Mine).Status);

        // An open swap the manager gives to someone directly, but not to a person who is already on then.
        var s2 = await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/rota/shifts", new { staffId = cookStaff.Id, date = day.AddDays(1), start = "09:00", end = "13:00" }, Json))
            .Content.ReadFromJsonAsync<JsonElement>(Json);
        (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/rota/publish", new { week = day.AddDays(1) }, Json)).EnsureSuccessStatusCode();
        var shift2 = (await cook.GetFromJsonAsync<MySwaps>("/api/me/swaps", Json))!.Shifts.Single();
        (await cook.PostAsJsonAsync("/api/me/swaps", new { rotaShiftId = shift2.Id }, Json)).EnsureSuccessStatusCode();
        var openId = (await manager.GetFromJsonAsync<OutletSwaps>($"/api/outlets/{outlet}/swaps", Json))!.Open.Single().Id;
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/swaps/{openId}/approve", new { }, Json)).StatusCode);
        (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/swaps/{openId}/approve", new { staffId = cashierStaff.Id }, Json)).EnsureSuccessStatusCode();
        _ = s2;

        // The labour plan counts both shifts. On a Thursday the second one is in the week after, so each day is read from its own week.
        async Task<LabourPlanDto> Plan(DateOnly week) => (await manager.GetFromJsonAsync<LabourPlanDto>($"/api/outlets/{outlet}/labour-plan?week={week:yyyy-MM-dd}", Json))!;
        var plan = await Plan(day);
        Assert.Equal(7, plan.Days.Count);
        Assert.Equal(7.5m, plan.Days.Single(d => d.Date == day).Hours);
        Assert.Equal(1500m, plan.Days.Single(d => d.Date == day).Cost);
        Assert.Equal(4m, (await Plan(day.AddDays(1))).Days.Single(d => d.Date == day.AddDays(1)).Hours);
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.GetAsync($"/api/outlets/{outlet}/labour-plan")).StatusCode);
    }

    [Fact]
    public async Task Fridge_sensors_and_hand_logs_alarm_managers_when_out_of_range()
    {
        var manager = await factory.As("lakeside.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        (await manager.PostAsJsonAsync("/api/devices", new { token = "ExponentPushToken[lakeside-manager-temps]", platform = "android" }, Json)).EnsureSuccessStatusCode();
        var cook = await factory.As("lakeside.cook");
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.PostAsJsonAsync($"/api/outlets/{outlet}/temps/sensors", new { name = "X", kind = "Fridge", device = false }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/temps/sensors", new { name = "Odd", kind = "Fridge", minC = 8, maxC = 2, device = false }, Json)).StatusCode);

        var chiller = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/temps/sensors", new { name = "Walk-in chiller", kind = "WalkIn", device = true }, Json))
            .Content.ReadFromJsonAsync<SensorCreated>(Json))!;
        Assert.StartsWith("ngt_", chiller.DeviceKey);
        var bain = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/temps/sensors", new { name = "Bain-marie", kind = "HotHold", device = false }, Json))
            .Content.ReadFromJsonAsync<SensorCreated>(Json))!;
        Assert.Null(bain.DeviceKey);

        // Hand logs: in range is fine; out of range needs a note and alarms at once.
        (await cook.PostAsJsonAsync($"/api/outlets/{outlet}/temps/readings", new { sensorId = bain.Id, celsius = 71.5 }, Json)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await cook.PostAsJsonAsync($"/api/outlets/{outlet}/temps/readings", new { sensorId = bain.Id, celsius = 50 }, Json)).StatusCode);
        (await cook.PostAsJsonAsync($"/api/outlets/{outlet}/temps/readings", new { sensorId = bain.Id, celsius = 50, note = "Reheated to 75 and turned up" }, Json)).EnsureSuccessStatusCode();
        Assert.Contains(factory.Alerts.To("ExponentPushToken[lakeside-manager-temps]"), a => a.Text.Contains("Bain-marie is at 50"));

        // The sensor posts with its key. A single blip doesn't alarm; two in a row do.
        var device = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await device.PostAsJsonAsync("/api/iot/temps", new { celsius = 3 }, Json)).StatusCode);
        device.DefaultRequestHeaders.Add("X-Device-Key", chiller.DeviceKey);
        (await device.PostAsJsonAsync("/api/iot/temps", new { celsius = 3.2 }, Json)).EnsureSuccessStatusCode();
        (await device.PostAsJsonAsync("/api/iot/temps", new { celsius = 9.1 }, Json)).EnsureSuccessStatusCode();
        Assert.DoesNotContain(factory.Alerts.To("ExponentPushToken[lakeside-manager-temps]"), a => a.Text.Contains("Walk-in chiller"));
        (await device.PostAsJsonAsync("/api/iot/temps", new { celsius = 9.4 }, Json)).EnsureSuccessStatusCode();
        Assert.Contains(factory.Alerts.To("ExponentPushToken[lakeside-manager-temps]"), a => a.Text.Contains("Walk-in chiller is at 9.4"));

        var view = (await cook.GetFromJsonAsync<OutletTemps>($"/api/outlets/{outlet}/temps", Json))!;
        Assert.Equal(2, view.InAlarm);
        var walkIn = view.Sensors.Single(s => s.Name == "Walk-in chiller");
        Assert.True(walkIn.Device);
        Assert.Equal(3, walkIn.Series.Count);
        Assert.Equal(2, view.Sensors.Single(s => s.Name == "Bain-marie").ChecksToday);
        Assert.Equal(3, view.Alarms.Count);
        Assert.Contains(view.Alarms, a => a.Note == "Reheated to 75 and turned up");

        // A new key stops the old one.
        var fresh = (await (await manager.PostAsync($"/api/outlets/{outlet}/temps/sensors/{chiller.Id}/key", null)).Content.ReadFromJsonAsync<SensorCreated>(Json))!;
        Assert.NotEqual(chiller.DeviceKey, fresh.DeviceKey);
        Assert.Equal(HttpStatusCode.Unauthorized, (await device.PostAsJsonAsync("/api/iot/temps", new { celsius = 3 }, Json)).StatusCode);
    }

    [Fact]
    public async Task Scanning_a_machines_QR_sticker_reports_a_breakdown_without_signing_in()
    {
        var manager = await factory.As("koramangala.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        (await manager.PostAsJsonAsync("/api/devices", new { token = "ExponentPushToken[kora-manager-qr]", platform = "android" }, Json)).EnsureSuccessStatusCode();
        (await manager.PostAsync($"/api/outlets/{outlet}/equipment/starter", null)).EnsureSuccessStatusCode();
        var cook = await factory.As("koramangala.cook");
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.PostAsync($"/api/outlets/{outlet}/equipment/qr-all", null)).StatusCode);
        var stickers = (await (await manager.PostAsync($"/api/outlets/{outlet}/equipment/qr-all", null)).Content.ReadFromJsonAsync<List<EquipmentQr>>(Json))!;
        Assert.Equal(9, stickers.Count);
        var fryerId = (await manager.GetFromJsonAsync<OutletEquipment>($"/api/outlets/{outlet}/equipment", Json))!.Items.Single(e => e.Kind == "Fryer").Id;
        var token = stickers.Single(s => s.Id == fryerId).Token;

        var anyone = factory.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await anyone.GetAsync("/api/shop/equipment/nope")).StatusCode);
        var info = (await anyone.GetFromJsonAsync<QrEquipment>($"/api/shop/equipment/{token}", Json))!;
        Assert.Equal("Deep fryer", info.Name);
        Assert.Equal("Working", info.Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await anyone.PostAsJsonAsync($"/api/shop/equipment/{token}/report", new { description = "", urgent = true }, Json)).StatusCode);
        (await anyone.PostAsJsonAsync($"/api/shop/equipment/{token}/report", new { description = "Oil not heating", urgent = true, name = "Ravi" }, Json)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await anyone.PostAsJsonAsync($"/api/shop/equipment/{token}/report", new { description = "Still broken", urgent = false }, Json)).StatusCode);
        Assert.Contains(factory.Alerts.To("ExponentPushToken[kora-manager-qr]"), a => a.Text.Contains("Urgent: Deep fryer reported broken"));
        info = (await anyone.GetFromJsonAsync<QrEquipment>($"/api/shop/equipment/{token}", Json))!;
        Assert.Equal("Broken", info.Status);
        Assert.Equal("Oil not heating (QR, Ravi)", info.OpenProblem);

        // A new sticker stops the old one working.
        var renewed = (await (await manager.PostAsync($"/api/outlets/{outlet}/equipment/{fryerId}/qr?renew=true", null)).Content.ReadFromJsonAsync<EquipmentQr>(Json))!;
        Assert.NotEqual(token, renewed.Token);
        Assert.Equal(HttpStatusCode.NotFound, (await anyone.GetAsync($"/api/shop/equipment/{token}")).StatusCode);
    }
}
