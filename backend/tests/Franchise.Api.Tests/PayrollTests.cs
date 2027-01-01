using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

public class PayrollRuleTests
{
    static readonly TimeZoneInfo Kathmandu = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu");
    // 09:00 in Kathmandu on a day of January 2027 (4 Jan is a Monday).
    static ClockSpan Day(int day, double hours)
    {
        var start = new DateTimeOffset(2027, 1, day, 9, 0, 0, TimeSpan.FromMinutes(345));
        return new(start, start.AddHours(hours));
    }

    [Fact]
    public void Overtime_counts_hours_past_8_a_day_then_past_48_a_week()
    {
        var t = Payroll.Defaults("NP");
        var (days, reg, ot) = Payroll.Hours([Day(4, 10), Day(5, 6)], Kathmandu, t);
        Assert.Equal((2, 14m, 2m), (days, reg, ot));

        // Seven 8-hour days in one week: 56 regular hours, 8 of them over the week limit.
        var week = Enumerable.Range(4, 7).Select(d => Day(d, 8)).ToList();
        Assert.Equal((7, 48m, 8m), Payroll.Hours(week, Kathmandu, t));
        // The same days split across two weeks (Sun 10 Jan, Mon 11 Jan) stay regular.
        Assert.Equal((2, 16m, 0m), Payroll.Hours([Day(10, 8), Day(11, 8)], Kathmandu, t));
    }

    [Fact]
    public void Nepal_pays_overtime_at_one_and_a_half_and_SSF_on_basic_pay()
    {
        var s = new Staff { Name = "Sita", HourlyRate = 100 };
        var p = Payroll.Compute(s, [Day(4, 10), Day(5, 6)], Kathmandu, Payroll.Defaults("NP"), bonus: 500, advance: 1000);
        Assert.Equal(1400m, p.RegularPay);
        Assert.Equal(300m, p.OvertimePay);
        Assert.Equal(2200m, p.Gross);
        var ssf = Assert.Single(p.Contributions);
        Assert.Equal(("SSF", 154m, 280m), (ssf.Name, ssf.Employee, ssf.Employer));
        Assert.Equal(2200m - 154m - 1000m, p.Net);
    }

    [Fact]
    public void India_caps_PF_and_drops_ESI_above_the_wage_limit()
    {
        var t = Payroll.Defaults("IN");
        var low = Payroll.Compute(new Staff { Name = "Asha", MonthlySalary = 18000 }, [], Kathmandu, t, 0, 0);
        Assert.Equal(1800m, low.Contributions.Single(c => c.Name == "PF").Employee); // 12% of the 15,000 cap
        Assert.Equal(135m, low.Contributions.Single(c => c.Name == "ESI").Employee);  // 0.75% of 18,000
        Assert.Equal(585m, low.Contributions.Single(c => c.Name == "ESI").Employer);

        var high = Payroll.Compute(new Staff { Name = "Ravi", MonthlySalary = 30000 }, [Day(4, 10)], Kathmandu, t, 0, 0);
        Assert.DoesNotContain(high.Contributions, c => c.Name == "ESI");
        // Salaried overtime: 30,000 / 208 an hour, twice over, for 2 hours.
        Assert.Equal(Math.Round(30000m / 208 * 2 * 2, 0, MidpointRounding.AwayFromZero), high.OvertimePay);

        var outOfFund = Payroll.Compute(new Staff { Name = "Gita", MonthlySalary = 18000, InContributions = false }, [], Kathmandu, t, 0, 0);
        Assert.Empty(outOfFund.Contributions);
        Assert.Equal(18000m, outOfFund.Net);
    }

    [Fact]
    public void Bad_terms_are_refused()
    {
        Assert.NotNull(Payroll.Problem(Payroll.Defaults("NP") with { OvertimeRate = 5 }));
        Assert.NotNull(Payroll.Problem(Payroll.Defaults("NP") with { Contributions = [new("X", 0.9m, 0)] }));
        Assert.Null(Payroll.Problem(Payroll.Defaults("IN")));
    }

    [Fact]
    public void Clocking_in_needs_to_be_near_the_outlet_when_it_is_on_the_map()
    {
        var o = new Outlet { Name = "Thamel", City = "Kathmandu", CountryCode = "NP", Latitude = 27.7154, Longitude = 85.3123 };
        Assert.Null(PayrollEndpoints.WhereProblem(o, new(27.7160, 85.3125, 20)));
        Assert.Contains("Turn on location", PayrollEndpoints.WhereProblem(o, null));
        Assert.Contains("m from Thamel", PayrollEndpoints.WhereProblem(o, new(27.7300, 85.3123, 10)));
        o.ClockRadiusM = 0;
        Assert.Null(PayrollEndpoints.WhereProblem(o, null));
        Assert.Null(PayrollEndpoints.WhereProblem(new Outlet { Name = "X", City = "Y", CountryCode = "IN" }, null));
    }
}

[Collection("db")]
public class PayrollApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    static readonly TimeZoneInfo Kathmandu = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu");

    static DateOnly LastMonth()
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Kathmandu).DateTime);
        return new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
    }

    static DateTimeOffset At(DateOnly d, int hour) => new DateTimeOffset(d.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.FromMinutes(345)).ToUniversalTime();

    [Fact]
    public async Task Staff_clock_in_on_their_phone_only_at_the_outlet()
    {
        var manager = await factory.As("thamel.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var staff = (await manager.GetFromJsonAsync<List<StaffDto>>($"/api/outlets/{outlet}/staff", Json))!;
        var cashierUser = (await manager.GetFromJsonAsync<List<JsonElement>>("/api/users", Json))!
            .Single(u => u.GetProperty("username").GetString() == "thamel.cashier").GetProperty("id").GetInt32();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var o = await db.Outlets.FindAsync(outlet);
            o!.Latitude = 27.7154; o.Longitude = 85.3123;
            await db.SaveChangesAsync();
        }

        var cashier = await factory.As("thamel.cashier");
        var before = (await cashier.GetFromJsonAsync<MyClock>("/api/me/clock", Json))!;
        Assert.False(before.Linked);
        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.PostAsJsonAsync("/api/me/clock-in", new { latitude = 27.7154, longitude = 85.3123 })).StatusCode);

        var s = staff[0];
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/staff/{s.Id}",
            new { name = s.Name, role = s.Role, hourlyRate = s.HourlyRate, monthlySalary = (decimal?)null, inContributions = true, userId = cashierUser })).StatusCode);
        // The same sign-in can't be linked twice.
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/staff/{staff[1].Id}",
            new { name = staff[1].Name, role = staff[1].Role, hourlyRate = staff[1].HourlyRate, inContributions = true, userId = cashierUser })).StatusCode);

        var far = await cashier.PostAsJsonAsync("/api/me/clock-in", new { latitude = 27.74, longitude = 85.33, accuracy = 15 });
        Assert.Equal(HttpStatusCode.BadRequest, far.StatusCode);
        Assert.Contains("m from", await far.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.PostAsJsonAsync("/api/me/clock-in", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await cashier.PostAsJsonAsync("/api/me/clock-in", new { latitude = 27.7156, longitude = 85.3121, accuracy = 12 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cashier.PostAsJsonAsync("/api/me/clock-in", new { latitude = 27.7156, longitude = 85.3121 })).StatusCode);
        var on = (await cashier.GetFromJsonAsync<MyClock>("/api/me/clock", Json))!;
        Assert.True(on.Linked && on.ClockedIn);
        Assert.Equal(150, on.RadiusM);
        Assert.Equal(HttpStatusCode.NoContent, (await cashier.PostAsJsonAsync("/api/me/clock-out", new { latitude = 27.75, longitude = 85.35 })).StatusCode);

        var clocks = (await manager.GetFromJsonAsync<List<ClockDto>>($"/api/outlets/{outlet}/staff/{s.Id}/clocks", Json))!;
        Assert.Contains(clocks, k => k.Source == "phone" && k.Located && k.ClockOut != null);

        // The cashier can't reach payroll or other people's clocks.
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/outlets/{outlet}/payroll/runs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/outlets/{outlet}/staff/{s.Id}/clocks")).StatusCode);
    }

    [Fact]
    public async Task A_month_is_worked_out_fixed_made_final_and_paid()
    {
        var manager = await factory.As("lakeside.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var staff = (await manager.GetFromJsonAsync<List<StaffDto>>($"/api/outlets/{outlet}/staff", Json))!;
        var (a, b) = (staff[0], staff[1]);
        var cashierUser = (await manager.GetFromJsonAsync<List<JsonElement>>("/api/users", Json))!
            .Single(u => u.GetProperty("username").GetString() == "lakeside.cashier").GetProperty("id").GetInt32();
        await manager.PutAsJsonAsync($"/api/outlets/{outlet}/staff/{a.Id}",
            new { name = a.Name, role = a.Role, hourlyRate = 100m, inContributions = true, userId = cashierUser });
        await manager.PutAsJsonAsync($"/api/outlets/{outlet}/staff/{b.Id}",
            new { name = b.Name, role = b.Role, hourlyRate = 0m, monthlySalary = 20000m, inContributions = false });

        var m = LastMonth();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            db.Shifts.AddRange(
                new Shift { StaffId = a.Id, ClockIn = At(m.AddDays(2), 9), ClockOut = At(m.AddDays(2), 19) },  // 10 h: 8 + 2 overtime
                new Shift { StaffId = a.Id, ClockIn = At(m.AddDays(3), 9), ClockOut = At(m.AddDays(3), 15) },  // 6 h
                new Shift { StaffId = a.Id, ClockIn = At(m.AddDays(5), 9) });                                // forgot to clock out
            await db.SaveChangesAsync();
        }

        var run = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/payroll/runs", new { month = m })).Content.ReadFromJsonAsync<PayRunDto>(Json))!;
        Assert.Equal("Draft", run.Status);
        var la = run.Lines.Single(l => l.StaffId == a.Id);
        Assert.Equal((14m, 2m, 1400m, 300m, 1), (la.RegularHours, la.OvertimeHours, la.RegularPay, la.OvertimePay, la.OpenClocks));
        Assert.Equal(154m, la.EmployeeContributions);
        var lb = run.Lines.Single(l => l.StaffId == b.Id);
        Assert.Equal(20000m, lb.Net);
        Assert.Empty(lb.Contributions);

        // Dashain bonus and an advance.
        run = (await (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/payroll/runs/{run.Id}/lines/{la.Id}",
            new { bonus = 500m, advance = 1000m, note = "Dashain bonus" })).Content.ReadFromJsonAsync<PayRunDto>(Json))!;
        la = run.Lines.Single(l => l.StaffId == a.Id);
        Assert.Equal((2200m, 2200m - 154m - 1000m), (la.Gross, la.Net));

        // The forgotten clock-out blocks the month until a manager fixes it.
        var blocked = await manager.PostAsync($"/api/outlets/{outlet}/payroll/runs/{run.Id}/finalize", null);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Contains("no clock-out", await blocked.Content.ReadAsStringAsync());
        var open = (await manager.GetFromJsonAsync<List<ClockDto>>($"/api/outlets/{outlet}/staff/{a.Id}/clocks?month={m:yyyy-MM-dd}", Json))!.Single(k => k.ClockOut == null);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/staff/clocks/{open.Id}",
            new { clockIn = open.ClockIn, clockOut = open.ClockIn.AddHours(4) })).StatusCode); // no reason given
        Assert.Equal(HttpStatusCode.OK, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/staff/clocks/{open.Id}",
            new { clockIn = open.ClockIn, clockOut = open.ClockIn.AddHours(4), note = "Forgot to clock out" })).StatusCode);
        // A missed day added by hand; it can't overlap another record.
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/staff/{a.Id}/clocks",
            new { clockIn = At(m.AddDays(2), 12), clockOut = At(m.AddDays(2), 14), note = "Double entry" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/staff/{a.Id}/clocks",
            new { clockIn = At(m.AddDays(6), 9), clockOut = At(m.AddDays(6), 11), note = "Phone was flat" })).StatusCode);

        run = (await (await manager.PostAsync($"/api/outlets/{outlet}/payroll/runs/{run.Id}/finalize", null)).Content.ReadFromJsonAsync<PayRunDto>(Json))!;
        Assert.Equal("Final", run.Status);
        la = run.Lines.Single(l => l.StaffId == a.Id);
        Assert.Equal((20m, 2m, 0), (la.RegularHours, la.OvertimeHours, la.OpenClocks));
        Assert.Equal(500m, la.Bonus);

        // Final months don't change.
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/staff/clocks/{open.Id}",
            new { clockIn = open.ClockIn, clockOut = open.ClockIn.AddHours(5), note = "Later change" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/payroll/runs/{run.Id}/lines/{la.Id}",
            new { bonus = 0m, advance = 0m })).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/payroll/runs/{run.Id}/lines/{la.Id}/paid", new { method = "Gold" })).StatusCode);
        run = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/payroll/runs/{run.Id}/lines/{la.Id}/paid", new { method = "eSewa" }))
            .Content.ReadFromJsonAsync<PayRunDto>(Json))!;
        Assert.Equal(1, run.Unpaid);

        var csv = await manager.GetStringAsync($"/api/outlets/{outlet}/payroll/runs/{run.Id}/csv");
        Assert.Contains("SSF (staff),SSF (employer)", csv);
        Assert.Contains("Dashain bonus", csv);

        // The cashier sees their own payslip and nobody else's.
        var cashier = await factory.As("lakeside.cashier");
        var slips = (await cashier.GetFromJsonAsync<List<PayslipDto>>("/api/me/payslips", Json))!;
        var slip = Assert.Single(slips);
        Assert.Equal(m, slip.Month);
        Assert.Equal(la.Net, slip.Line.Net);
        Assert.Equal("eSewa", slip.Line.PaidMethod);

        var owner = await factory.As("owner");
        var report = await owner.GetFromJsonAsync<JsonElement>($"/api/reports/payroll?month={m:yyyy-MM-dd}", Json);
        var row = report.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("outletId").GetInt32() == outlet);
        Assert.Equal("Final", row.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/reports/payroll")).StatusCode);
    }

    [Fact]
    public async Task Managers_change_overtime_funds_and_the_clock_in_distance()
    {
        var manager = await factory.As("koramangala.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var terms = (await manager.GetFromJsonAsync<PayrollTermsDto>($"/api/outlets/{outlet}/payroll/terms", Json))!;
        Assert.True(terms.Default);
        Assert.Equal(2m, terms.Terms.OvertimeRate);
        Assert.Equal(["PF", "ESI"], terms.Terms.Contributions.Select(c => c.Name));

        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/payroll/terms",
            new { terms = terms.Terms with { DayHours = 20 } })).StatusCode);
        var saved = (await (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/payroll/terms",
            new { terms = terms.Terms with { DayHours = 9 }, clockRadiusM = 300 })).Content.ReadFromJsonAsync<PayrollTermsDto>(Json))!;
        Assert.False(saved.Default);
        Assert.Equal((9m, 300), (saved.Terms.DayHours, saved.ClockRadiusM));

        var thisMonth = LastMonth().AddMonths(1);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/payroll/runs", new { month = thisMonth.AddMonths(1) })).StatusCode);
        var draft = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/payroll/runs", new { month = thisMonth })).Content.ReadFromJsonAsync<PayRunDto>(Json))!;
        // A month can be previewed while it runs but made final only once it ends.
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsync($"/api/outlets/{outlet}/payroll/runs/{draft.Id}/finalize", null)).StatusCode);
    }

    [Fact]
    public async Task People_who_joined_or_left_are_paid_for_the_days_they_worked_there_and_leave_the_team()
    {
        var manager = await factory.As("koramangala.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var url = $"/api/outlets/{outlet}/staff";
        var m = LastMonth();
        var days = DateTime.DaysInMonth(m.Year, m.Month);
        async Task<int> Hire(string name)
        {
            var id = (await (await manager.PostAsJsonAsync(url, new { name, role = "Cook", hourlyRate = 0 }, Json)).Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetInt32();
            (await manager.PutAsJsonAsync($"{url}/{id}", new { name, role = "Cook", hourlyRate = 0m, monthlySalary = 30000m, inContributions = false }, Json)).EnsureSuccessStatusCode();
            return id;
        }
        var (always, joined, left, gone) = (await Hire("Always"), await Hire("Joined"), await Hire("Left"), await Hire("Gone"));
        Task<HttpResponseMessage> Dates(int id, DateOnly? joinedOn, DateOnly? leftOn) => manager.PutAsJsonAsync($"{url}/{id}/dates", new { joinedOn, leftOn }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, (await Dates(joined, m.AddDays(5), m.AddDays(4))).StatusCode);
        (await Dates(joined, m.AddDays(10), null)).EnsureSuccessStatusCode();
        (await Dates(left, null, m.AddDays(9))).EnsureSuccessStatusCode();
        (await Dates(gone, null, m.AddDays(-1))).EnsureSuccessStatusCode();
        // An app that doesn't know about the dates doesn't wipe them.
        (await manager.PutAsJsonAsync($"{url}/{left}", new { name = "Left", role = "Cook", hourlyRate = 0m, monthlySalary = 30000m, inContributions = false }, Json)).EnsureSuccessStatusCode();
        var people = (await manager.GetFromJsonAsync<List<StaffDto>>(url, Json))!;
        Assert.Equal(m.AddDays(9), people.Single(p => p.Id == left).LeftOn);
        Assert.Equal(m.AddDays(10), people.Single(p => p.Id == joined).JoinedOn);

        var run = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/payroll/runs", new { month = m })).Content.ReadFromJsonAsync<PayRunDto>(Json))!;
        decimal Pay(int id) => run.Lines.Single(l => l.StaffId == id).Net;
        decimal Part(int worked) => Math.Round(30000m * worked / days, 0, MidpointRounding.AwayFromZero);
        Assert.Equal((30000m, Part(days - 10), Part(10)), (Pay(always), Pay(joined), Pay(left)));
        Assert.DoesNotContain(run.Lines, l => l.StaffId == gone);
        Assert.Contains(run.Warnings, w => w.Contains("Joined") && w.Contains("part of the month"));

        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsync($"{url}/{left}/clock-in", null)).StatusCode);
        var week = Rota.WeekOf(DateOnly.FromDateTime(DateTime.UtcNow));
        var rota = (await manager.GetFromJsonAsync<RotaDto>($"/api/outlets/{outlet}/rota?week={week:yyyy-MM-dd}", Json))!;
        Assert.Contains(rota.Staff, s => s.Id == joined);
        Assert.DoesNotContain(rota.Staff, s => s.Id == left);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/rota/shifts",
            new { staffId = left, date = week.AddDays(3), start = "09:00", end = "17:00", breakMinutes = 30 }, Json)).StatusCode);

        // Someone still on the rota has to be replaced before their last day is set.
        (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/rota/shifts",
            new { staffId = always, date = week.AddDays(10), start = "09:00", end = "17:00", breakMinutes = 30 }, Json)).EnsureSuccessStatusCode();
        var onRota = await Dates(always, null, week.AddDays(8));
        Assert.Equal(HttpStatusCode.Conflict, onRota.StatusCode);
        Assert.Contains("rota", await onRota.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Salaries_count_towards_the_day_only_while_people_work_there()
    {
        var manager = await factory.As("connaughtplace.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        async Task<List<decimal>> Labour() => (await manager.GetFromJsonAsync<PrimeCost>($"/api/outlets/{outlet}/prime-cost?days=7", Json))!.Daily.Select(d => d.Labour).ToList();
        var before = await Labour();
        var id = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/staff", new { name = "Short stay", role = "Cook", hourlyRate = 0 }, Json)).Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("id").GetInt32();
        (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/staff/{id}", new { name = "Short stay", role = "Cook", hourlyRate = 0m, monthlySalary = 30000m, inContributions = false }, Json)).EnsureSuccessStatusCode();
        var today = Loyalty.Today(Countries.India, DateTimeOffset.UtcNow);
        (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/staff/{id}/dates", new { joinedOn = today.AddDays(-3), leftOn = today.AddDays(-2) }, Json)).EnsureSuccessStatusCode();
        var added = (await Labour()).Zip(before, (a, b) => a - b).ToList();
        Assert.Equal([0m, 0m, 0m, 1000m, 1000m, 0m, 0m], added);
    }
}
