using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Domain;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class OpsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0, 0xFF, 0xD9];

    static MultipartFormDataContent Photo(byte[] bytes, string name = "p.jpg")
    {
        var f = new ByteArrayContent(bytes);
        f.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return new MultipartFormDataContent { { f, "file", name } };
    }

    [Fact]
    public async Task Outlets_tick_daily_lists_head_office_audits_and_failures_become_actions()
    {
        var hq = await factory.As("hq");
        var cook = await factory.As("thamel.cook");
        var manager = await factory.As("thamel.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;

        // The starting lists are there.
        var templates = (await hq.GetFromJsonAsync<List<OpsTemplateDto>>("/api/ops/templates", Json))!;
        Assert.Equal(["Daily", "Daily", "Audit", "Onboarding"], templates.Select(t => t.Kind));
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/ops/templates")).StatusCode);

        var ops = (await cook.GetFromJsonAsync<OutletOps>($"/api/outlets/{outlet}/ops", Json))!;
        var opening = ops.Daily.Single(d => d.Template.Name == "Opening checklist");
        Assert.Null(opening.Run);

        // The cook opens up: starting twice gives the same run.
        var run = (await (await cook.PostAsJsonAsync($"/api/outlets/{outlet}/ops/runs", new { templateId = opening.Template.Id }, Json)).Content.ReadFromJsonAsync<OpsRunDto>(Json))!;
        Assert.Equal(run.Id, (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/ops/runs", new { templateId = opening.Template.Id }, Json)).Content.ReadFromJsonAsync<OpsRunDto>(Json))!.Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await cook.PostAsync($"/api/outlets/{outlet}/ops/runs/{run.Id}/complete", null)).StatusCode);

        OpsRunDto r = run;
        for (var i = 0; i < run.Total; i++)
            r = (await (await cook.PutAsJsonAsync($"/api/outlets/{outlet}/ops/runs/{run.Id}/items/{i}", new { ok = i != 2, note = i == 2 ? "Two milk packets expired" : null }, Json))
                .Content.ReadFromJsonAsync<OpsRunDto>(Json))!;
        Assert.Equal("Thamel cook", r.Items[0].By);
        // The fridge item needs a photo before the list can be finished.
        Assert.True(r.Items[0].Photo);
        Assert.Equal(HttpStatusCode.BadRequest, (await cook.PostAsync($"/api/outlets/{outlet}/ops/runs/{run.Id}/complete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await cook.PostAsync($"/api/outlets/{outlet}/ops/runs/{run.Id}/items/0/photo", Photo("not a photo"u8.ToArray()))).StatusCode);
        foreach (var i in r.Items.Where(i => i.Photo))
            r = (await (await cook.PostAsync($"/api/outlets/{outlet}/ops/runs/{run.Id}/items/{i.Index}/photo", Photo(Jpeg))).Content.ReadFromJsonAsync<OpsRunDto>(Json))!;
        var photo = r.Items[0].PhotoUrl!;
        Assert.Equal("image/jpeg", (await factory.CreateClient().GetAsync(photo)).Content.Headers.ContentType!.MediaType);

        var done = (await (await cook.PostAsync($"/api/outlets/{outlet}/ops/runs/{run.Id}/complete", null)).Content.ReadFromJsonAsync<OpsRunDto>(Json))!;
        Assert.Equal(1, done.CriticalFails);
        Assert.Equal(Math.Round(8m / 9, 3), done.Score);
        Assert.Equal(HttpStatusCode.Conflict, (await cook.PutAsJsonAsync($"/api/outlets/{outlet}/ops/runs/{run.Id}/items/0", new { ok = false }, Json)).StatusCode);

        // The failed critical item is an action due tomorrow; closing it needs a note and a photo.
        var action = Assert.Single((await manager.GetFromJsonAsync<List<OpsActionDto>>($"/api/outlets/{outlet}/ops/actions", Json))!);
        Assert.True(action.Critical);
        Assert.Equal("Two milk packets expired", action.Note);
        Assert.Equal(done.Date.AddDays(1), action.Due);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/ops/actions/{action.Id}/done", new { note = "Thrown away" }, Json)).StatusCode);
        (await manager.PostAsync($"/api/outlets/{outlet}/ops/actions/{action.Id}/photo", Photo(Jpeg))).EnsureSuccessStatusCode();
        Assert.Equal("Done", (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/ops/actions/{action.Id}/done", new { note = "Thrown away, stock rotated" }, Json))
            .Content.ReadFromJsonAsync<OpsActionDto>(Json))!.Status);

        // Audits are head office's: the outlet can't start or fill one in.
        var auditTemplate = ops.AuditTemplates.Single();
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/ops/runs", new { templateId = auditTemplate.Id }, Json)).StatusCode);
        var audit = (await (await hq.PostAsJsonAsync($"/api/outlets/{outlet}/ops/runs", new { templateId = auditTemplate.Id }, Json)).Content.ReadFromJsonAsync<OpsRunDto>(Json))!;
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/ops/runs/{audit.Id}/items/0", new { ok = true }, Json)).StatusCode);
        for (var i = 0; i < audit.Total; i++)
        {
            await hq.PutAsJsonAsync($"/api/outlets/{outlet}/ops/runs/{audit.Id}/items/{i}", new { ok = i is not (6 or 7) }, Json);
            if (audit.Items[i].Photo) await hq.PostAsync($"/api/outlets/{outlet}/ops/runs/{audit.Id}/items/{i}/photo", Photo(Jpeg));
        }
        var scored = (await (await hq.PostAsync($"/api/outlets/{outlet}/ops/runs/{audit.Id}/complete", null)).Content.ReadFromJsonAsync<OpsRunDto>(Json))!;
        Assert.Equal(0, scored.CriticalFails);
        Assert.Equal(Math.Round(10m / 12, 3), scored.Score);
        var actions = (await manager.GetFromJsonAsync<List<OpsActionDto>>($"/api/outlets/{outlet}/ops/actions", Json))!;
        Assert.Equal(2, actions.Count);
        Assert.All(actions, a => Assert.Equal(scored.Date.AddDays(7), a.Due));

        // Head office sees every outlet at a glance.
        var overview = (await hq.GetFromJsonAsync<List<OpsOverviewRow>>("/api/ops/overview", Json))!;
        var thamel = overview.Single(o => o.OutletId == outlet);
        Assert.Equal((1, 2), (thamel.DailyDone, thamel.DailyTotal));
        Assert.Equal(["Closing checklist"], thamel.DailyMissing);
        Assert.Equal(scored.Score, thamel.LastAudit!.Score);
        Assert.Equal(2, thamel.OpenActions);

        // Onboarding a new outlet: the manager ticks steps off; it finishes only when every step is done.
        var onboard = (await (await hq.PostAsJsonAsync($"/api/outlets/{outlet}/ops/runs", new { templateId = ops.OnboardingTemplates.Single().Id }, Json)).Content.ReadFromJsonAsync<OpsRunDto>(Json))!;
        Assert.Equal(HttpStatusCode.OK, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/ops/runs/{onboard.Id}/items/0", new { ok = true }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.PutAsJsonAsync($"/api/outlets/{outlet}/ops/runs/{onboard.Id}/items/1", new { ok = true }, Json)).StatusCode);
        Assert.Equal(1, (await hq.GetFromJsonAsync<List<OpsOverviewRow>>("/api/ops/overview", Json))!.Single(o => o.OutletId == outlet).Onboarding!.Answered);

        // Head office edits a list; runs already made keep their own copy.
        var edited = templates[0] with { Items = [new OpsItem("Lights on"), new OpsItem("Music on")] };
        (await hq.PutAsJsonAsync($"/api/ops/templates/{edited.Id}", new { edited.Name, Kind = OpsKind.Daily, edited.CountryCode, edited.Active, edited.SortOrder, edited.Items }, Json)).EnsureSuccessStatusCode();
        Assert.Equal(9, (await cook.GetFromJsonAsync<OpsRunDto>($"/api/outlets/{outlet}/ops/runs/{run.Id}", Json))!.Total);
    }
}
