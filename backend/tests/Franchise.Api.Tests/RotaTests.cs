using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Domain;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

public class RotaRuleTests
{
    static readonly TimeZoneInfo Kathmandu = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu");
    static RotaShift Shift(int day, int startH, int endH, int breakMin = 0) =>
        new() { StaffId = 1, Date = new DateOnly(2027, 1, day), Start = new TimeOnly(startH, 0), End = new TimeOnly(endH, 0), BreakMinutes = breakMin };

    [Fact]
    public void A_shift_ending_at_or_before_its_start_runs_past_midnight()
    {
        Assert.Equal(7.5m, Rota.Hours(new DateOnly(2027, 1, 4), new TimeOnly(18, 0), new TimeOnly(2, 0), 30));
        Assert.Equal(8m, Rota.Hours(new DateOnly(2027, 1, 4), new TimeOnly(9, 0), new TimeOnly(17, 0), 0));
    }

    [Fact]
    public void Warnings_for_long_days_long_weeks_and_short_rest()
    {
        var w = Rota.Warnings("Sita", [Shift(4, 8, 18), Shift(5, 2, 10), Shift(6, 9, 17), Shift(7, 9, 17), Shift(8, 9, 17), Shift(9, 9, 17), Shift(10, 9, 17)]);
        Assert.Contains(w, x => x.Contains("10 hours on Mon 4 Jan"));
        Assert.Contains(w, x => x.Contains("58 hours this week"));
        Assert.Contains(w, x => x.Contains("only 8 hours off before Tue 02:00"));
        Assert.Empty(Rota.Warnings("Ram", [Shift(4, 9, 17), Shift(5, 9, 17)]));
    }

    [Fact]
    public void Attendance_is_on_time_late_or_no_show()
    {
        var shift = Shift(4, 9, 17); // 09:00 Kathmandu = 03:15 UTC
        var start = new DateTimeOffset(2027, 1, 4, 3, 15, 0, TimeSpan.Zero);
        var after = start.AddHours(12);
        Assert.Equal(AttendanceStatus.Upcoming, Rota.Attendance(shift, Kathmandu, [], start.AddMinutes(-5)).Status);
        Assert.Equal(AttendanceStatus.NotIn, Rota.Attendance(shift, Kathmandu, [], start.AddHours(1)).Status);
        Assert.Equal(AttendanceStatus.NoShow, Rota.Attendance(shift, Kathmandu, [], after).Status);

        var onTime = Rota.Attendance(shift, Kathmandu, [new Shift { ClockIn = start.AddMinutes(-7), ClockOut = start.AddHours(8) }], after);
        Assert.Equal(AttendanceStatus.OnTime, onTime.Status);
        Assert.Equal(8.12m, onTime.WorkedHours);

        var late = Rota.Attendance(shift, Kathmandu, [new Shift { ClockIn = start.AddMinutes(25), ClockOut = start.AddHours(8) }], after);
        Assert.Equal(AttendanceStatus.Late, late.Status);
        Assert.Equal(25, late.LateMinutes);

        Assert.Equal(AttendanceStatus.OnShift, Rota.Attendance(shift, Kathmandu, [new Shift { ClockIn = start }], start.AddHours(2)).Status);
    }
}

[Collection("db")]
public class RotaApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    const string Week = "2027-01-04"; // a Monday

    async Task<(HttpClient Manager, int Outlet, List<StaffDto> Staff)> Setup(string slug)
    {
        var manager = await factory.As($"{slug}.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var staff = (await manager.GetFromJsonAsync<List<StaffDto>>($"/api/outlets/{outlet}/staff", Json))!;
        return (manager, outlet, staff);
    }

    static Task<HttpResponseMessage> Add(HttpClient http, int outlet, int staffId, string date, string start, string end, int breakMinutes = 0) =>
        http.PostAsJsonAsync($"/api/outlets/{outlet}/rota/shifts", new { staffId, date, start, end, breakMinutes });

    [Fact]
    public async Task Manager_plans_a_week_and_staff_see_it_once_published()
    {
        var (manager, outlet, staff) = await Setup("thamel");
        var a = staff[0];
        Assert.Equal(HttpStatusCode.Created, (await Add(manager, outlet, a.Id, "2027-01-05", "09:00", "17:00", 30)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Add(manager, outlet, a.Id, "2027-01-06", "18:00", "02:00")).StatusCode);
        // Overlaps the overnight shift.
        Assert.Equal(HttpStatusCode.Conflict, (await Add(manager, outlet, a.Id, "2027-01-07", "01:00", "06:00")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Add(manager, outlet, a.Id, "2027-01-08", "06:00", "22:00")).StatusCode);

        var cashier = await factory.As("thamel.cashier");
        Assert.Equal(HttpStatusCode.Forbidden, (await Add(cashier, outlet, a.Id, "2027-01-09", "09:00", "12:00")).StatusCode);
        var draft = (await cashier.GetFromJsonAsync<RotaDto>($"/api/outlets/{outlet}/rota?week=2027-01-07", Json))!;
        Assert.Equal(new DateOnly(2027, 1, 4), draft.WeekStart);
        Assert.Empty(draft.Shifts);
        Assert.Null(draft.LabourCost);

        var mine = (await manager.GetFromJsonAsync<RotaDto>($"/api/outlets/{outlet}/rota?week={Week}", Json))!;
        Assert.Equal(2, mine.Unpublished);
        Assert.Equal(15.5m, mine.Hours);
        Assert.Equal(Math.Round(15.5m * a.HourlyRate, 2), mine.LabourCost);
        Assert.Equal(AttendanceStatus.Upcoming, mine.Shifts[0].Attendance.Status);

        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/rota/publish", new { week = Week })).StatusCode);
        var seen = (await cashier.GetFromJsonAsync<RotaDto>($"/api/outlets/{outlet}/rota?week={Week}", Json))!;
        Assert.Equal(2, seen.Shifts.Count);
        Assert.All(seen.Staff, s => Assert.Null(s.Cost));
    }

    [Fact]
    public async Task Copying_last_week_makes_drafts_and_skips_clashes()
    {
        var (manager, outlet, staff) = await Setup("lakeside");
        await Add(manager, outlet, staff[0].Id, "2027-01-04", "09:00", "17:00");
        await Add(manager, outlet, staff[1].Id, "2027-01-04", "12:00", "20:00");
        await Add(manager, outlet, staff[1].Id, "2027-01-11", "13:00", "15:00"); // already in next week, clashes with the copy

        var res = await manager.PostAsJsonAsync($"/api/outlets/{outlet}/rota/copy", new { fromWeek = "2027-01-04", toWeek = "2027-01-11" });
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, body.GetProperty("copied").GetInt32());
        Assert.Equal(1, body.GetProperty("skipped").GetInt32());
        var next = (await manager.GetFromJsonAsync<RotaDto>($"/api/outlets/{outlet}/rota?week=2027-01-11", Json))!;
        Assert.Equal(2, next.Shifts.Count);
        Assert.All(next.Shifts, s => Assert.False(s.Published));
    }

    [Fact]
    public async Task Shifts_can_be_moved_and_removed_only_at_your_own_outlet()
    {
        var (manager, outlet, staff) = await Setup("koramangala");
        var created = await (await Add(manager, outlet, staff[0].Id, "2027-01-05", "10:00", "14:00")).Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/rota/shifts/{id}",
            new { staffId = staff[0].Id, date = "2027-01-05", start = "11:00", end = "15:00", breakMinutes = 0, note = "Inventory count" })).StatusCode);
        var rota = (await manager.GetFromJsonAsync<RotaDto>($"/api/outlets/{outlet}/rota?week={Week}", Json))!;
        Assert.Equal(new TimeOnly(11, 0), rota.Shifts.Single().Start);
        Assert.Equal("Inventory count", rota.Shifts.Single().Note);

        var other = await factory.As("thamel.manager");
        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync($"/api/outlets/{outlet}/rota/shifts/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/outlets/{outlet}/rota/shifts/{id}")).StatusCode);
    }
}
