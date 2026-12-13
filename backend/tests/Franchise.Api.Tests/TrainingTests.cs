using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

[Collection("db")]
public class TrainingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Staff_take_their_courses_on_the_phone_and_managers_and_head_office_see_who_is_up_to_date()
    {
        var cook = await factory.As("thamel.cook");
        var mine = (await cook.GetFromJsonAsync<List<MyCourse>>("/api/me/training", Json))!;
        // Starting courses: the cook gets welcome, food safety and allergens, not the till course.
        Assert.Equal(["Welcome to Nepali Grains", "Food safety basics", "Allergens"], mine.Select(c => c.Title).ToArray());
        Assert.All(mine, c => Assert.Equal("NotStarted", c.Status));
        var till = (await (await factory.As("hq")).GetFromJsonAsync<List<CourseDto>>("/api/training/courses", Json))!.Single(c => c.Title == "Using the till");
        Assert.Equal(HttpStatusCode.NotFound, (await cook.GetAsync($"/api/me/training/{till.Id}")).StatusCode);

        var safety = mine.Single(c => c.Title == "Food safety basics");
        var take = (await cook.GetFromJsonAsync<CourseToTake>($"/api/me/training/{safety.Id}", Json))!;
        Assert.Equal(4, take.Lessons.Count);
        Assert.Equal(5, take.Quiz.Count);
        Assert.DoesNotContain("answer", await (await cook.GetAsync($"/api/me/training/{safety.Id}")).Content.ReadAsStringAsync()); // the right answers stay on the server

        Assert.Equal(HttpStatusCode.BadRequest, (await cook.PostAsJsonAsync($"/api/me/training/{safety.Id}/submit", new { answers = new[] { 1 } }, Json)).StatusCode);
        var fail = (await (await cook.PostAsJsonAsync($"/api/me/training/{safety.Id}/submit", new { answers = new[] { 1, 0, 0, 0, 0 } }, Json)).Content.ReadFromJsonAsync<QuizResult>(Json))!;
        Assert.Equal(40, fail.Score);
        Assert.False(fail.Passed);
        Assert.Equal([2, 3, 4], fail.Wrong.ToArray());
        Assert.Null(fail.Correct);
        Assert.Equal("Failed", fail.Status.Status);
        var pass = (await (await cook.PostAsJsonAsync($"/api/me/training/{safety.Id}/submit", new { answers = new[] { 1, 0, 1, 2, 0 } }, Json)).Content.ReadFromJsonAsync<QuizResult>(Json))!;
        Assert.Equal(80, pass.Score);
        Assert.True(pass.Passed);
        Assert.Equal("Done", pass.Status.Status);
        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(12), pass.Status.ValidUntil);

        // The manager sees the team; the cook has 1 of 3 required courses.
        var manager = await factory.As("thamel.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var team = (await manager.GetFromJsonAsync<OutletTraining>($"/api/outlets/{outlet}/training", Json))!;
        var row = team.PeopleRows.Single(p => p.Role == "Cook");
        Assert.Equal(1, row.RequiredDone);
        Assert.Equal(3, row.RequiredTotal);
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.GetAsync($"/api/outlets/{outlet}/training")).StatusCode);

        // A pass from 13 months ago has expired.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var managerId = await db.Users.Where(u => u.Username == "thamel.manager").Select(u => u.Id).SingleAsync();
            db.TrainingResults.Add(new TrainingResult { CourseId = safety.Id, UserId = managerId, OutletId = outlet, At = DateTimeOffset.UtcNow.AddMonths(-13), Score = 100, Passed = true });
            await db.SaveChangesAsync();
        }
        var hq = await factory.As("hq");
        var all = (await hq.GetFromJsonAsync<List<OutletTraining>>("/api/training/compliance", Json))!;
        var thamel = all.Single(o => o.OutletId == outlet);
        Assert.Equal(1, thamel.Expired);
        Assert.Equal("Expired", thamel.PeopleRows.Single(p => p.Role == "Manager").Courses.Single(c => c.CourseId == safety.Id).Status);
        Assert.Equal(4, all.Count);
    }

    [Fact]
    public async Task Head_office_writes_courses_for_chosen_roles_and_bad_ones_are_refused()
    {
        var hq = await factory.As("hq");
        var good = new
        {
            title = "Delivery safety", summary = "Riding safely", roles = new[] { "Rider" }, countryCode = "IN", required = true, refreshMonths = (int?)null, passPercent = 100,
            lessons = new[] { new { title = "Helmet", text = "Always wear a helmet.", videoUrl = "https://example.com/v" } },
            quiz = new[] { new { text = "Helmet?", options = new[] { "Always", "Sometimes" }, answer = 0 } }, active = true, sortOrder = 9,
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync("/api/training/courses", good with { roles = new[] { "Owner" } }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync("/api/training/courses",
            good with { quiz = new[] { new { text = "Helmet?", options = new[] { "Always", "Sometimes" }, answer = 5 } } }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync("/api/training/courses",
            good with { lessons = new[] { new { title = "Helmet", text = "x", videoUrl = "javascript:alert(1)" } } }, Json)).StatusCode);
        (await hq.PostAsJsonAsync("/api/training/courses", good, Json)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("thamel.manager")).PostAsJsonAsync("/api/training/courses", good, Json)).StatusCode);
        // Only India's cooks and cashiers don't see it; a Nepal cook doesn't either.
        Assert.DoesNotContain((await (await factory.As("thamel.cook")).GetFromJsonAsync<List<MyCourse>>("/api/me/training", Json))!, c => c.Title == "Delivery safety");
    }
}
