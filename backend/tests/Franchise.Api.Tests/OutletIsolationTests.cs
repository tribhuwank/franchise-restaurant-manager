using System.Collections.Concurrent;
using System.Net;
using Franchise.Api.Data;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

/// <summary>Thousands of random requests from one outlet's staff: they never see another outlet's records and never change them.</summary>
[Collection("db")]
public class OutletIsolationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    const string Ours = "zqours", Theirs = "zqtheirs";
    const int Rounds = 6;

    [Fact]
    public async Task Staff_never_see_or_change_another_outlets_records()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var (thamel, lakeside) = (await db.Outlets.Where(o => o.Name == "Thamel").Select(o => o.Id).SingleAsync(), await db.Outlets.Where(o => o.Name == "Lakeside").Select(o => o.Id).SingleAsync());
        await Isolation.MarkOutletAsync(db, lakeside, Theirs);
        await Isolation.MarkOutletAsync(db, thamel, Ours);
        var staff = new List<HttpClient>();
        foreach (var role in new[] { "manager", "cashier", "cook", "rider", "tablemanager", "frontdesk" }) staff.Add(await factory.As($"thamel.{role}"));
        await Accounting.PostAsync(db, TimeProvider.System); // any request can make the books catch up on every outlet's own sales, so get that done first
        var before = await Isolation.FingerprintAsync(db, lakeside);

        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>();
        var random = new Random(Isolation.Seed);
        // Reads first, then changes, so the changes can't hide anything the reads should have found.
        var reads = Plan(Isolation.Routes(endpoints, "GET"));
        var writes = Plan(Isolation.Routes(endpoints, "POST", "PUT", "PATCH", "DELETE"));
        Assert.True(reads.Count + writes.Count > 5000, $"only {reads.Count + writes.Count} requests");
        List<(HttpClient Http, HttpRequestMessage Request, int At)> Plan(List<(string Method, string Pattern)> routes)
        {
            var plan = (from r in routes from _ in Enumerable.Range(0, Rounds) from http in staff from at in new[] { thamel, lakeside }
                select (http, Isolation.Request(r.Method, Isolation.Fill(r.Pattern, random, at, "NP") + (r.Method == "GET" ? $"?outletId={at}" : ""), random, at), at)).ToArray();
            random.Shuffle(plan);
            return [.. plan];
        }

        var problems = new ConcurrentBag<string>();
        var (sawOurs, worked) = (0, 0);
        foreach (var plan in new[] { reads, writes })
            await Parallel.ForEachAsync(plan, new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (p, ct) =>
            {
                var res = await p.Http.SendAsync(p.Request, ct);
                var text = await res.Content.ReadAsStringAsync(ct);
                var what = $"{p.Request.Method} {p.Request.RequestUri} gave {(int)res.StatusCode}";
                if (text.Contains(Theirs)) problems.Add($"{what} and showed the other outlet's records");
                if (res.IsSuccessStatusCode && p.Request.RequestUri!.ToString().Contains($"/outlets/{lakeside}/") && !p.Request.RequestUri.ToString().Contains("/api/shop/")) problems.Add($"{what} at the other outlet");
                if (res.StatusCode == HttpStatusCode.InternalServerError) problems.Add(what);
                if (text.Contains(Ours)) Interlocked.Increment(ref sawOurs);
                if (res.IsSuccessStatusCode && p.Request.Method != HttpMethod.Get) Interlocked.Increment(ref worked);
            });

        Assert.True(problems.IsEmpty, $"seed {Isolation.Seed}\n" + string.Join("\n", problems.Distinct().Order().Take(40).Concat(factory.Crashes.All.Take(3))));
        // The test itself has to be able to see records and make changes, or passing would mean nothing.
        Assert.True(sawOurs > 100 && worked > 50, $"saw our own records {sawOurs} times and changed something {worked} times");
        var after = await Isolation.FingerprintAsync(db, lakeside);
        // The audit log is the exception: it notes who was turned away.
        Assert.Equal([], after.Where(t => before[t.Key] != t.Value && !t.Key.Contains("AuditEntries")).Select(t => t.Key));
    }
}
