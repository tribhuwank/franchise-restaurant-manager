using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class EquipmentTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Staff_report_a_breakdown_the_manager_fixes_it_and_logs_services_with_costs_in_the_books()
    {
        var manager = await factory.As("thamel.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var cook = await factory.As("thamel.cook");
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.PostAsync($"/api/outlets/{outlet}/equipment/starter", null)).StatusCode);
        (await manager.PostAsync($"/api/outlets/{outlet}/equipment/starter", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsync($"/api/outlets/{outlet}/equipment/starter", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/equipment", new { name = "Mixer", kind = "Blender" }, Json)).StatusCode);

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu")).DateTime);
        (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/equipment", new { name = "Tandoor", kind = "Oven", installedOn = today.AddDays(-88), serviceEveryDays = 90,
            warrantyUntil = today.AddYears(1), serviceContact = "Himal Kitchen Services 9801000000" }, Json)).EnsureSuccessStatusCode();
        var view = (await cook.GetFromJsonAsync<OutletEquipment>($"/api/outlets/{outlet}/equipment", Json))!;
        Assert.Equal(10, view.Items.Count);
        var tandoor = view.Items.Single(e => e.Name == "Tandoor");
        Assert.Equal(2, tandoor.DaysToService);
        Assert.True(tandoor.InWarranty);
        Assert.Equal(1, view.ServiceDue);

        // Any staff member reports a breakdown; only one open at a time.
        var fryer = view.Items.Single(e => e.Kind == "Fryer");
        Assert.Equal(HttpStatusCode.BadRequest, (await cook.PostAsJsonAsync($"/api/outlets/{outlet}/equipment/{fryer.Id}/report", new { description = " ", urgent = true }, Json)).StatusCode);
        (await cook.PostAsJsonAsync($"/api/outlets/{outlet}/equipment/{fryer.Id}/report", new { description = "Thermostat not holding heat", urgent = true }, Json)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await cook.PostAsJsonAsync($"/api/outlets/{outlet}/equipment/{fryer.Id}/report", new { description = "Again", urgent = false }, Json)).StatusCode);
        view = (await manager.GetFromJsonAsync<OutletEquipment>($"/api/outlets/{outlet}/equipment", Json))!;
        Assert.Equal(1, view.Broken);
        var job = Assert.Single(view.Open);
        Assert.Equal("Thamel cook", job.ReportedBy);
        var hq = await factory.As("hq");
        var all = (await hq.GetFromJsonAsync<EquipmentOverview>("/api/equipment", Json))!;
        Assert.Equal(1, all.Broken);
        Assert.Single(all.Open);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/equipment")).StatusCode);

        // The manager fixes it (paid in cash) and services the tandoor (owed to the vendor).
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.PostAsJsonAsync($"/api/outlets/{outlet}/equipment/jobs/{job.Id}/fix", new { note = "x" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/equipment/jobs/{job.Id}/fix", new { cost = 2500 }, Json)).StatusCode);
        (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/equipment/jobs/{job.Id}/fix", new { note = "New thermostat", vendor = "Himal Kitchen Services", cost = 2500, paidWith = "Cash" }, Json)).EnsureSuccessStatusCode();
        (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/equipment/{tandoor.Id}/service", new { note = "Cleaned burners", cost = 1200, paidWith = "Owed" }, Json)).EnsureSuccessStatusCode();
        view = (await manager.GetFromJsonAsync<OutletEquipment>($"/api/outlets/{outlet}/equipment", Json))!;
        Assert.Equal(0, view.Broken);
        Assert.Empty(view.Open);
        Assert.Equal(90, view.Items.Single(e => e.Name == "Tandoor").DaysToService);
        Assert.Equal(3700, view.SpendThisMonth);
        Assert.Equal(2, view.Recent.Count);

        var journals = (await hq.GetFromJsonAsync<List<JournalDto>>($"/api/accounting/{outlet}/journals", Json))!.Where(j => j.Source == "repair").ToList();
        Assert.Equal(3700, journals.Sum(j => j.Lines.Single(l => l.AccountCode == "6300").Debit));
        Assert.Equal(2500, journals.Sum(j => j.Lines.Where(l => l.AccountCode == "1000").Sum(l => l.Credit)));
        Assert.Equal(1200, journals.Sum(j => j.Lines.Where(l => l.AccountCode == "2000").Sum(l => l.Credit)));
    }
}
