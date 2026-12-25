using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Franchise.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

/// <summary>Nonsense sent to every address of the API, made from what each one expects: missing, empty, far too long, negative, enormous. It may be refused, but the server never crashes on it.</summary>
[Collection("db")]
public class NoCrashTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    enum Kind { Right, Null, Empty, Long, Negative, Huge, OneWrong }

    /// <summary>A value for one field. Right ones are believable, so the request gets past the first checks.</summary>
    static JsonNode? Make(Type type, string name, Kind kind, Random random, int depth = 0)
    {
        var t = Nullable.GetUnderlyingType(type) ?? type;
        if (kind == Kind.Null && depth > 0 && (!t.IsValueType || t != type)) return null;
        if (t == typeof(string)) return kind switch
        {
            Kind.Empty => "", Kind.Long => new string('x', 5000), Kind.Huge => "नमस्ते \u0001\uFFFF 😀 '; DROP TABLE x; --",
            _ => Regex.IsMatch(name, "phone", RegexOptions.IgnoreCase) ? "9841234567" : Regex.IsMatch(name, "method", RegexOptions.IgnoreCase) ? "Cash" : Regex.IsMatch(name, "country", RegexOptions.IgnoreCase) ? "NP" : Regex.IsMatch(name, "date|month", RegexOptions.IgnoreCase) ? "2026-12-25" : "Test text",
        };
        if (t == typeof(bool)) return random.Next(2) == 0;
        if (t == typeof(int) || t == typeof(long) || t == typeof(short)) return kind switch { Kind.Negative => -5, Kind.Huge => t == typeof(short) ? short.MaxValue : int.MaxValue, Kind.Empty => 0, _ => random.Next(1, 6) };
        if (t == typeof(decimal)) return kind switch { Kind.Negative => -5m, Kind.Huge => decimal.MaxValue, Kind.Empty => 0m, _ => random.Next(1, 500) };
        if (t == typeof(double) || t == typeof(float)) return kind switch { Kind.Negative => -500d, Kind.Huge => 1e30, _ => 27.7 };
        if (t == typeof(Guid)) return Guid.NewGuid().ToString();
        if (t == typeof(DateOnly)) return kind switch { Kind.Negative => "0001-01-01", Kind.Huge => "9999-12-31", _ => $"{DateTime.UtcNow.AddDays(random.Next(-3, 9)):yyyy-MM-dd}" };
        if (t == typeof(DateTimeOffset) || t == typeof(DateTime)) return kind switch { Kind.Negative => "0001-01-01T00:00:00Z", Kind.Huge => "9999-12-31T23:59:59Z", _ => $"{DateTime.UtcNow.AddHours(random.Next(1, 90)):O}" };
        if (t == typeof(TimeOnly)) return "13:00";
        if (t.IsEnum) return kind == Kind.Huge ? 999 : Enum.GetNames(t)[random.Next(Enum.GetNames(t).Length)];
        if (t.IsGenericType && t.GetInterfaces().Append(t).Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDictionary<,>)))
            return kind == Kind.Empty ? new JsonObject() : new JsonObject { ["x"] = Make(t.GetGenericArguments()[1], name, kind, random, depth + 1) };
        if (t != typeof(JsonElement) && (t.IsArray || t.IsGenericType && typeof(System.Collections.IEnumerable).IsAssignableFrom(t)))
        {
            var of = t.IsArray ? t.GetElementType()! : t.GetGenericArguments()[0];
            return kind == Kind.Empty || depth > 4 ? new JsonArray() : new JsonArray(Make(of, name, kind, random, depth + 1), Make(of, name, kind == Kind.Null ? Kind.Right : kind, random, depth + 1));
        }
        if (!t.IsClass || t == typeof(JsonElement) || t == typeof(object) || depth > 4) return new JsonObject();
        var made = new JsonObject();
        var fields = t.GetProperties().Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && p.Name != "EqualityContract").ToList();
        var wrong = kind == Kind.OneWrong && fields.Count > 0 ? fields[random.Next(fields.Count)] : null;
        foreach (var f in fields)
            made[JsonNamingPolicy.CamelCase.ConvertName(f.Name)] = Make(f.PropertyType, f.Name, kind != Kind.OneWrong ? kind : f == wrong ? (Kind)random.Next(1, 6) : Kind.Right, random, depth + 1);
        return made;
    }

    // The same nonsense every time, so a change is never blocked by something it didn't cause. Try others with FRANCHISE_TEST_SEED.
    static readonly int Seed = int.TryParse(Environment.GetEnvironmentVariable("FRANCHISE_TEST_SEED"), out var s) ? s : 1;

    [Fact]
    public async Task Hidden_characters_are_dropped_and_impossible_years_refused()
    {
        var manager = await factory.As("thamel.manager");
        var outlet = (await manager.GetFromJsonAsync<JsonElement>("/api/outlets"))[0].GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.Created, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/staff", new { name = "Maya\u0000 \u0001राई", role = "Cook", hourlyRate = 200 })).StatusCode);
        Assert.Contains("\"Maya राई\"", Regex.Unescape(await manager.GetStringAsync($"/api/outlets/{outlet}/staff")));
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.GetAsync($"/api/outlets/{outlet}/waste?from=9999-12-31&to=9999-12-31")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/rota/publish", new { week = "9999-12-31" })).StatusCode);
    }

    [Fact]
    public async Task Health_says_when_the_database_is_gone()
    {
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync("/health")).StatusCode);
        using var cut = factory.WithWebHostBuilder(b => b.UseSetting("ConnectionStrings:Default", "Host=localhost;Port=1;Database=none;Username=x;Password=x;Timeout=2"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await cut.CreateClient().GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task Nonsense_is_refused_and_never_crashes_the_server()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var outlet = await db.Outlets.Where(o => o.Name == "Thamel").Select(o => o.Id).SingleAsync();
        await Isolation.MarkOutletAsync(db, outlet, "crash");
        await Isolation.MarkHeadOfficeAsync(db, "NP", outlet, "crash");
        HttpClient[] people = [await factory.As("owner"), await factory.As("thamel.manager"), factory.CreateClient()];
        var random = new Random(Seed);
        var routes = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText is { } p && Regex.IsMatch(p, "^/?api/") && !Regex.IsMatch(p, "/auth|/users|password|two-step"))
            .SelectMany(e => e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [], (e, m) => (Method: m, Path: "/" + e.RoutePattern.RawText!.TrimStart('/'), Body: e.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType,
                Query: e.Metadata.GetMetadata<MethodInfo>()?.GetParameters().Where(q => q.Name is not null && !e.RoutePattern.RawText.Contains($"{{{q.Name}") && (q.ParameterType.IsValueType || q.ParameterType == typeof(string)) && q.ParameterType != typeof(CancellationToken)).ToArray() ?? []))
            .Where(r => r.Method != "HEAD").ToList();
        Assert.True(routes.Count(r => r.Body is not null) > 150, $"only {routes.Count(r => r.Body is not null)} addresses with a known body");

        var plan = (from r in routes from http in people from kind in Enum.GetValues<Kind>().Append(Kind.OneWrong).Append(Kind.OneWrong).Append(Kind.OneWrong) select (r, http, kind)).ToArray();
        random.Shuffle(plan);
        var requests = plan.Select(p =>
        {
            var url = Isolation.Fill(p.r.Path, random, outlet, "NP");
            // Leaving the question part out altogether is one of the ways to get it wrong.
            if (p.r.Query.Length > 0 && p.kind != Kind.Null)
                url += "?" + string.Join("&", p.r.Query.Select(q => $"{q.Name}={Uri.EscapeDataString(string.Concat((Make(q.ParameterType, q.Name!, p.kind, random)?.ToString() ?? "").Take(200)))}"));
            var body = p.r.Method == "GET" ? null : p.r.Body is null ? "{}" : Make(p.r.Body, "", p.kind, random)?.ToJsonString() ?? "null";
            return (p.http, Body: body, Request: new HttpRequestMessage(new HttpMethod(p.r.Method), url) { Content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json") }, p.r.Path);
        }).ToList();

        var crashes = new ConcurrentDictionary<string, string>();
        var worked = 0;
        await Parallel.ForEachAsync(requests, new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (x, ct) =>
        {
            var res = await x.http.SendAsync(x.Request, ct);
            if (res.StatusCode == HttpStatusCode.InternalServerError) crashes.TryAdd($"{x.Request.Method} {x.Path}", $"{x.Request.RequestUri} {(x.Body is { } b ? b[..Math.Min(300, b.Length)] : "")}");
            if (res.IsSuccessStatusCode) Interlocked.Increment(ref worked);
        });
        Assert.True(crashes.IsEmpty, $"seed {Seed}, {crashes.Count} addresses crashed\n" + string.Join("\n", crashes.OrderBy(c => c.Key).Take(60).Select(c => $"{c.Key}\n    {c.Value}"))
            + "\n" + string.Join("\n", factory.Crashes.All.GroupBy(c => Regex.Replace(c.Split('\n')[0], @"\d+", "N")).OrderByDescending(g => g.Count()).Take(40).Select(g => $"{g.Count()} x {g.Key}\n" + string.Join("\n", g.First().Split('\n').Where(l => l.Contains("Franchise.Api.Modules")).Take(1)))));
        Assert.True(worked > 200, $"only {worked} requests got through, so this proved little");
    }
}
