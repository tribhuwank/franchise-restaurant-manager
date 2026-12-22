using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Franchise.Api.Data;
using Franchise.Api.Modules;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Franchise.Api.Tests;

/// <summary>Modules running as separate services: a gateway that runs none, one service per module, all on the same database.</summary>
public class ModuleHostingTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    WebApplicationFactory<Program> Service(string host, params (string Module, WebApplicationFactory<Program>? At)[] remotes)
    {
        var f = api.WithWebHostBuilder(b =>
        {
            b.UseSetting("Modules:Host", host);
            foreach (var (m, _) in remotes) b.UseSetting($"Modules:Remotes:{m}", $"http://{m.ToLowerInvariant()}");
        });
        f.Services.GetRequiredService<ModuleForwarder>().Client = new HttpMessageInvoker(new ByHost(remotes.ToDictionary(r => r.Module.ToLowerInvariant(), r => r.At)));
        return f;
    }

    /// <summary>Stands in for the network: sends each request to the test service with that host name. A null service is switched off.</summary>
    sealed class ByHost(Dictionary<string, WebApplicationFactory<Program>?> services) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct) =>
            services[req.RequestUri!.Host] is { } f
                ? new HttpMessageInvoker(f.Server.CreateHandler()).SendAsync(req, ct)
                : throw new HttpRequestException("Connection refused");
    }

    async Task<HttpClient> Owner(WebApplicationFactory<Program> at)
    {
        var http = at.CreateClient();
        var login = await http.PostAsJsonAsync("/api/auth/login", new { username = "owner", password = Seed.DemoPassword });
        login.EnsureSuccessStatusCode();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await login.Content.ReadFromJsonAsync<LoginResponse>())!.Token);
        return http;
    }

    [Fact]
    public async Task A_gateway_with_no_modules_answers_everything_through_the_other_services()
    {
        var gateway = Service("none", [.. ModuleRegistry.Names.Select(n => (n, (WebApplicationFactory<Program>?)Service(n)))]);
        var http = await Owner(gateway);
        foreach (var path in new[] { "/api/outlets", "/api/outlets/1/orders", "/api/menu", "/api/gift-cards", "/api/training/courses", "/api/discounts", "/api/reports/franchise", "/api/assistant", "/api/outlets/1/hotel" })
        {
            var res = await http.GetAsync(path);
            Assert.True(res.StatusCode == HttpStatusCode.OK, $"{path}: {res.StatusCode}");
            Assert.Single(res.Headers.GetValues("X-Content-Type-Options"));
        }
        // The service that runs the module still checks who is asking.
        Assert.Equal(HttpStatusCode.Unauthorized, (await gateway.CreateClient().GetAsync("/api/menu")).StatusCode);
        Assert.Empty((await http.GetFromJsonAsync<JsonElement>("/health")).GetProperty("modules").EnumerateArray());
    }

    [Fact]
    public async Task One_service_being_down_leaves_the_others_working()
    {
        var gateway = Service("Platform,Selling", ("Growth", null));
        var http = await Owner(gateway);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/outlets/1/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await http.GetAsync("/api/discounts")).StatusCode);
        // No address set for this one at all.
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await http.GetAsync("/api/menu")).StatusCode);
    }

    [Fact]
    public async Task Two_services_pointing_at_each_other_do_not_loop()
    {
        var b = Service("Platform", ("Growth", api));
        b.Services.GetRequiredService<ModuleForwarder>().Client = new HttpMessageInvoker(new ByHost(new() { ["growth"] = b }));
        var http = await Owner(b);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await http.GetAsync("/api/discounts")).StatusCode);
    }

    [Fact]
    public void Every_endpoint_belongs_to_a_module()
    {
        var untagged = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<ModuleTag>() is null).Select(e => e.RoutePattern.RawText).ToList();
        Assert.Equal(["/health", "/hosting/domain"], untagged);
    }

    [Fact]
    public void Background_jobs_run_only_with_their_module()
    {
        static string[] Jobs(IServiceProvider s) => [.. s.GetServices<IHostedService>().Select(j => j.GetType()).Where(t => t.Namespace!.StartsWith("Franchise")).Select(t => t.Name).Order()];
        Assert.Equal(["AccountingSweeper", "AlertWorker"], Jobs(Service("Finance").Services));
        Assert.Equal(["AlertWorker"], Jobs(Service("none").Services));
        // Every job runs somewhere, and none twice (alerts are sent by the service that saved the order).
        var split = ModuleRegistry.Names.SelectMany(n => Jobs(Service(n).Services)).Where(j => j != "AlertWorker").Order();
        Assert.Equal(Jobs(api.Services).Where(j => j != "AlertWorker"), split);
    }

    [Fact]
    public void A_mistyped_module_name_stops_the_service_from_starting()
    {
        static ModuleHosting Read(string key, string value) => ModuleHosting.From(new ConfigurationBuilder().AddInMemoryCollection([new(key, value)]).Build());
        Assert.Throws<InvalidOperationException>(() => Read("Modules:Host", "Seling"));
        Assert.Throws<InvalidOperationException>(() => Read("Modules:Remotes:Selling", "selling:8080"));
        Assert.Equal(9, Read("Modules:Host", "").Hosted.Count);
        Assert.False(Read("Modules:Host", "").Split);
        Assert.Equal(["Selling"], Read("Modules:Host", "selling").Hosted);
    }
}
