using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Modules.Assistant;
using Franchise.Api.Modules.Selling;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

/// <summary>The AI assistant with a stand-in for the language model: what it's told, who may ask, its daily limit, and what happens when it's off or down.</summary>
[Collection("db")]
public class AssistantTests(ApiFactory api) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    sealed class FakeModel : HttpMessageHandler
    {
        public Func<string, Task<HttpResponseMessage>> Answer = _ => Say("Fine.");
        public List<JsonElement> Asked { get; } = [];
        public static Task<HttpResponseMessage> Say(string text) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new { choices = new[] { new { message = new { role = "assistant", content = text } } }, usage = new { prompt_tokens = 100, completion_tokens = 20 } }),
        });

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Assert.Equal("http://model.test/v1/chat/completions", req.RequestUri!.ToString());
            var body = await req.Content!.ReadFromJsonAsync<JsonElement>(ct);
            lock (Asked) Asked.Add(body);
            return await Answer(body.GetProperty("messages")[1].GetProperty("content").GetString()!).WaitAsync(ct);
        }

        public string LastQuestion => Asked[^1].GetProperty("messages")[1].GetProperty("content").GetString()!;
    }

    readonly FakeModel model = new();
    WebApplicationFactory<Program> on = null!;

    public async Task InitializeAsync()
    {
        on = With();
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        await db.AiUses.ExecuteDeleteAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    WebApplicationFactory<Program> With(params (string Key, string Value)[] more) => api.WithWebHostBuilder(b =>
    {
        b.UseSetting("Ai:Url", "http://model.test/v1/");
        b.UseSetting("Ai:Model", "small");
        foreach (var (k, v) in more) b.UseSetting(k, v);
        b.ConfigureTestServices(s => s.AddHttpClient(LanguageModel.Client).ConfigurePrimaryHttpMessageHandler(() => model));
    });

    static async Task<HttpClient> SignIn(WebApplicationFactory<Program> at, string user)
    {
        var http = at.CreateClient();
        var login = await http.PostAsJsonAsync("/api/auth/login", new { username = user, password = Seed.DemoPassword });
        login.EnsureSuccessStatusCode();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await login.Content.ReadFromJsonAsync<LoginResponse>())!.Token);
        return http;
    }

    static async Task<string> Why(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()!;

    static async Task<AssistantAnswer> Ask(HttpClient http, string question, string? language = null)
    {
        var r = await http.PostAsJsonAsync("/api/assistant/ask", new { question, language });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<AssistantAnswer>())!;
    }

    [Fact]
    public async Task Without_a_model_the_usual_questions_are_answered_from_the_reports()
    {
        var hq = await SignIn(api, "owner");
        Assert.False((await hq.GetFromJsonAsync<AssistantStatus>("/api/assistant"))!.On);
        // Only texts need a model.
        var draft = await hq.PostAsJsonAsync("/api/assistant/draft", new { kind = "Notice", points = "clean the fryers" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, draft.StatusCode);
        Assert.Contains("isn't switched on", await Why(draft));

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var stock = await db.StockLevels.Include(s => s.Ingredient).Where(s => s.OutletId == 1).OrderBy(s => s.IngredientId).FirstAsync();
        stock.Quantity = 0;
        stock.ParLevel = 10;
        await db.SaveChangesAsync();

        var manager = await SignIn(api, "thamel.manager");
        var low = await Ask(manager, "Which stock is low?");
        Assert.False(low.Ai);
        Assert.Contains($"{stock.Ingredient!.Name}: 0 {stock.Ingredient.Unit} left, run out", low.Text);
        Assert.Equal(low.Text, (await Ask(manager, "is anything running low", "Nepali")).Text);
        Assert.Contains("run out", (await Ask(manager, "What should I do first today?")).Text);
        Assert.StartsWith("Sales today are Rs ", (await Ask(manager, "how much did we sell, any sales today")).Text);
        Assert.Contains("clocked in", (await Ask(manager, "Who is working now?")).Text);
        Assert.Contains("stock", (await Ask(manager, "Tell me a joke")).Text);
        // Another outlet stays out of reach.
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/api/assistant/ask", new { question = "Which stock is low?", outletId = 2 })).StatusCode);
        Assert.DoesNotContain("couldn't match", (await Ask(hq, "What needs attention at my outlets?")).Text);
        Assert.Contains("own Assistant page", (await Ask(hq, "Which stock is low?")).Text);

        Assert.Empty(model.Asked);
        Assert.Empty(await db.AiUses.ToListAsync());
    }

    [Theory]
    [InlineData("What should I do first today?")]
    [InlineData("How are sales going today?")]
    [InlineData("Which stock is low?")]
    [InlineData("Which dishes sell best?")]
    [InlineData("What should we prepare for tomorrow?")]
    [InlineData("Who is working now?")]
    public async Task The_outlet_pages_own_questions_never_wait_for_the_model(string question)
    {
        var a = await Ask(await SignIn(on, "thamel.manager"), question);
        Assert.False(a.Ai);
        Assert.NotEmpty(a.Text);
        Assert.DoesNotContain("couldn't match", a.Text);
        Assert.Empty(model.Asked);
    }

    [Fact]
    public async Task A_model_that_is_down_leaves_the_reports_to_answer()
    {
        var manager = await SignIn(on, "thamel.manager");
        model.Answer = _ => FakeModel.Say("Steady.");
        Assert.True((await Ask(manager, "Why are sales steady?")).Ai);
        // The model speaks Nepali; the app's own answers don't.
        Assert.True((await Ask(manager, "Which stock is low?", "Nepali")).Ai);
        model.Answer = _ => throw new HttpRequestException("refused");
        var own = await Ask(manager, "Why are sales steady?");
        Assert.False(own.Ai);
        Assert.Contains("days", own.Text);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await manager.PostAsJsonAsync("/api/assistant/ask", new { question = "Tell me a joke" })).StatusCode);
    }

    [Fact]
    public async Task Answers_come_from_the_askers_own_reports()
    {
        var owner = await SignIn(on, "owner");
        model.Answer = _ => FakeModel.Say("<think>hmm</think>Sales were INR **98,765**.");
        var a = (await (await owner.PostAsJsonAsync("/api/assistant/ask", new { question = "How are sales?", language = "Nepali" })).Content.ReadFromJsonAsync<AssistantAnswer>())!;
        Assert.Equal("Sales were INR 98,765.", a.Text);
        Assert.Equal(["it isn't written in Nepali", "98,765 isn't in your reports"], a.Check);
        Assert.Contains("Thamel", model.LastQuestion);
        Assert.Contains("Lakeside", model.LastQuestion);
        Assert.StartsWith("REPORT\nNeeds attention", model.LastQuestion);
        Assert.EndsWith("Write in Nepali. नेपाली भाषामा मात्र लेख्नुहोस्।", model.LastQuestion);
        Assert.Equal("none", model.Asked[^1].GetProperty("reasoning_effort").GetString());

        // A manager gets their own outlet only, today's work included, whatever they ask for.
        var manager = await SignIn(on, "thamel.manager");
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsJsonAsync("/api/assistant/ask", new { question = "What should I do first?" })).StatusCode);
        Assert.Contains("Today at Thamel", model.LastQuestion);
        Assert.DoesNotContain("Lakeside", model.LastQuestion);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/api/assistant/ask", new { question = "Lakeside sales?", outletId = 2 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await SignIn(on, "thamel.cashier")).PostAsJsonAsync("/api/assistant/ask", new { question = "Sales?" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await on.CreateClient().PostAsJsonAsync("/api/assistant/ask", new { question = "Sales?" })).StatusCode);

        // Counted, without keeping what was asked.
        var use = Assert.Single((await owner.GetFromJsonAsync<AssistantUseRow[]>("/api/assistant/usage"))!);
        Assert.Equal((2, 0, 200L, 40L), (use.Requests, use.Failed, use.TokensIn, use.TokensOut));
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/assistant/usage")).StatusCode);
    }

    [Fact]
    public async Task Drafts_fit_the_page_and_point_out_made_up_numbers()
    {
        var hq = await SignIn(on, "owner");
        model.Answer = _ => FakeModel.Say("Hi {name}, get 50% off momo this Friday! " + string.Concat(Enumerable.Repeat("Come and eat with us. ", 30)));
        var d = (await (await hq.PostAsJsonAsync("/api/assistant/draft", new { kind = "Campaign", points = "momo offer on Friday, 20% off" })).Content.ReadFromJsonAsync<AssistantAnswer>())!;
        Assert.InRange(d.Text.Length, 150, 300);
        Assert.EndsWith(".", d.Text);
        Assert.Equal(["50 isn't in your notes"], d.Check);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync("/api/assistant/draft", new { kind = "Poem", points = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync("/api/assistant/draft", new { kind = "Notice", points = " " })).StatusCode);
    }

    [Fact]
    public async Task Guest_advice_never_covers_allergies_and_leaves_out_who_the_guest_is()
    {
        var cashier = await SignIn(on, "thamel.cashier");
        using var scope = on.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var guest = new Customer { Phone = "9841555001", CountryCode = "NP", Name = "Sita Karki", Preferences = "Likes it hot" };
        var allergic = new Customer { Phone = "9841555002", CountryCode = "NP", Name = "Hari", Allergies = "Dairy" };
        db.AddRange(guest, allergic);
        await db.SaveChangesAsync();
        async Task<string> Ask(int? customerId, string question) => (await (await cashier.PostAsJsonAsync("/api/outlets/1/assistant/guest", new { customerId, question }))
            .Content.ReadFromJsonAsync<AssistantAnswer>())!.Text;

        Assert.Equal("Fine.", await Ask(guest.Id, "What should I suggest?"));
        Assert.Contains("Likes it hot", model.LastQuestion);
        Assert.DoesNotContain("9841555001", model.LastQuestion);
        Assert.DoesNotContain("Karki", model.LastQuestion);

        // An allergy on the guest's card or in the question: the model isn't asked at all.
        foreach (var (id, q) in new (int?, string)[] { (allergic.Id, "What should I suggest?"), (guest.Id, "Any gluten free mains?"), (null, "She is allergic to prawns"), (null, "उहाँलाई एलर्जी छ") })
            Assert.Equal(AssistantEndpoints.NotForAllergies, await Ask(id, q));
        Assert.Single(model.Asked);
        var rules = (await (await cashier.PostAsJsonAsync("/api/outlets/1/concierge", new { customerId = allergic.Id, question = "What is dairy free?" })).Content.ReadFromJsonAsync<ConciergeReply>())!;
        Assert.Contains(rules.Tips, t => t.Kind == "allergy");
        Assert.NotNull(rules.Answer);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync("/api/outlets/2/assistant/guest", new { question = "Hi?" })).StatusCode);
    }

    [Fact]
    public async Task A_model_that_is_down_or_slow_says_so_and_a_busy_one_is_not_counted()
    {
        var at = With(("Ai:WaitSeconds", "0"), ("Ai:TimeoutSeconds", "5"));
        var hq = await SignIn(at, "owner");
        model.Answer = _ => throw new HttpRequestException("refused");
        var down = await hq.PostAsJsonAsync("/api/assistant/draft", new { kind = "Notice", points = "clean the fryers" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, down.StatusCode);
        Assert.Contains("didn't answer", await Why(down));

        var hold = new TaskCompletionSource<HttpResponseMessage>();
        model.Answer = _ => hold.Task;
        var before = model.Asked.Count;
        var first = hq.PostAsJsonAsync("/api/assistant/draft", new { kind = "Notice", points = "clean the fryers" });
        while (model.Asked.Count == before) await Task.Delay(20);
        var second = await hq.PostAsJsonAsync("/api/assistant/draft", new { kind = "Notice", points = "clean the fryers" });
        Assert.Contains("busy", await Why(second));
        // Nobody answers the first one, so its time limit does.
        Assert.Contains("didn't answer", await Why(await first));

        var use = Assert.Single((await hq.GetFromJsonAsync<AssistantUseRow[]>("/api/assistant/usage"))!);
        Assert.Equal((2, 2), (use.Requests, use.Failed));
    }

    [Fact]
    public async Task The_daily_limit_stops_it_and_the_servers_own_limit_wins()
    {
        var at = With(("Ai:DailyLimit", "1"));
        var hq = await SignIn(at, "owner");
        Assert.Equal(1, (await hq.GetFromJsonAsync<AssistantStatus>("/api/assistant"))!.DailyLimit);
        Assert.Equal(HttpStatusCode.OK, (await hq.PostAsJsonAsync("/api/assistant/draft", new { kind = "Dish", points = "buckwheat, spinach" })).StatusCode);
        var over = await hq.PostAsJsonAsync("/api/assistant/draft", new { kind = "Dish", points = "buckwheat, spinach" });
        Assert.Equal(HttpStatusCode.TooManyRequests, over.StatusCode);
        Assert.Contains("tomorrow", await Why(over));
    }

    [Theory]
    [InlineData("Sales were 48,200", "Sales 48213", 0)] // rounded
    [InlineData("बिक्री ४८२१३ भयो", "Sales 48213", 0)] // Nepali digits
    [InlineData("Sales were 58,213", "Sales 48213", 1)]
    [InlineData("Do these 3 things", "Sales 48213", 0)]
    public void Numbers_are_checked(string answer, string given, int unknown) =>
        Assert.Equal(unknown, AssistantEndpoints.UnknownNumbers(answer, given, "reports").Count);
}
