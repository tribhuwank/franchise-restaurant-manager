using System.Net;
using Microsoft.AspNetCore.Http.Features;
using Yarp.ReverseProxy.Forwarder;

namespace Franchise.Api.Modules;

/// <summary>Which module an endpoint belongs to.</summary>
public sealed record ModuleTag(string Module);

/// <summary>
/// Which modules this program runs, and where the others are.
/// <c>Modules:Host</c> is a comma-separated list of module names; empty means all eight (one program), "none" means only pass requests on (a gateway).
/// <c>Modules:Remotes:&lt;name&gt;</c> is the address of the service that runs a module this one doesn't.
/// </summary>
public sealed class ModuleHosting
{
    public required IReadOnlySet<string> Hosted { get; init; }
    public required IReadOnlyDictionary<string, string> Remotes { get; init; }

    /// <summary>True when some modules run elsewhere, so another service can change what this one has cached.</summary>
    public bool Split => ModuleRegistry.Names.Any(n => !Hosted.Contains(n));

    public bool IsHosted(string module) => Hosted.Contains(module);

    public static ModuleHosting From(IConfiguration config)
    {
        var raw = config["Modules:Host"]?.Trim() ?? "";
        var hosted = raw == "" ? ModuleRegistry.Names
            : raw.Equals("none", StringComparison.OrdinalIgnoreCase) ? []
            : raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(n => Known(n, "Modules:Host"));
        var remotes = new Dictionary<string, string>();
        foreach (var r in config.GetSection("Modules:Remotes").GetChildren().Where(r => !string.IsNullOrWhiteSpace(r.Value)))
        {
            if (!Uri.TryCreate(r.Value, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https"))
                throw new InvalidOperationException($"Modules:Remotes:{r.Key} must be a web address such as http://selling:8080, not \"{r.Value}\".");
            remotes[Known(r.Key, "Modules:Remotes")] = r.Value!.TrimEnd('/');
        }
        return new ModuleHosting { Hosted = hosted.ToHashSet(), Remotes = remotes };
    }

    // A typo here would quietly switch a module off, so refuse to start instead.
    static string Known(string name, string setting) => ModuleRegistry.Names.FirstOrDefault(n => n.Equals(name, StringComparison.OrdinalIgnoreCase))
        ?? throw new InvalidOperationException($"{setting}: there is no module called \"{name}\". Use {string.Join(", ", ModuleRegistry.Names)}.");
}

/// <summary>
/// Passes a request for a module that runs elsewhere on to its service, live connections (kitchen screens) included.
/// The routes come from the modules' own endpoints, so there is no second list of addresses to keep up to date.
/// </summary>
public sealed class ModuleForwarder(ModuleHosting hosting, IHttpForwarder forwarder, ILogger<ModuleForwarder> log) : IDisposable
{
    /// <summary>Marks a request that has been passed on once, so two services that each think the other runs a module can't bounce it forever.</summary>
    public const string HopHeader = "X-Module-Hop";

    /// <summary>How requests reach the other services. Tests swap it.</summary>
    public HttpMessageInvoker Client { get; set; } = new(new SocketsHttpHandler
    {
        UseProxy = false,
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.None,
        UseCookies = false,
        EnableMultipleHttp2Connections = true,
        ConnectTimeout = TimeSpan.FromSeconds(5),
        // Look addresses up again now and then: a restarted service can come back on another one.
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
    });

    // A free model on an ordinary computer can take minutes over an answer.
    static readonly ForwarderRequestConfig Slow = new() { ActivityTimeout = TimeSpan.FromMinutes(6) };

    public async Task InvokeAsync(HttpContext http, RequestDelegate next)
    {
        if (http.GetEndpoint()?.Metadata.GetMetadata<ModuleTag>()?.Module is not { } module || hosting.IsHosted(module))
        {
            await next(http);
            return;
        }
        if (!hosting.Remotes.TryGetValue(module, out var address) || http.Request.Headers.ContainsKey(HopHeader))
        {
            log.LogError("{Path} belongs to {Module}, which doesn't run here and has no usable address (Modules:Remotes:{Module})", http.Request.Path, module, module);
            await Unavailable(http);
            return;
        }
        // The service that runs the module checks uploads against its own limit.
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size) size.MaxRequestBodySize = null;
        var error = await forwarder.SendAsync(http, address, Client, module == "Assistant" ? Slow : ForwarderRequestConfig.Empty, Transformer.Instance);
        if (error == ForwarderError.None || http.RequestAborted.IsCancellationRequested) return;
        log.LogWarning(http.GetForwarderErrorFeature()?.Exception, "Couldn't reach {Module} at {Address}: {Error}", module, address, error);
        if (!http.Response.HasStarted) await Unavailable(http);
    }

    static Task Unavailable(HttpContext http) =>
        Results.Problem("This part of the app isn't available right now. Try again in a minute.", statusCode: StatusCodes.Status503ServiceUnavailable).ExecuteAsync(http);

    public void Dispose() => Client.Dispose();

    sealed class Transformer : HttpTransformer
    {
        public static readonly Transformer Instance = new();

        public override async ValueTask TransformRequestAsync(HttpContext http, HttpRequestMessage req, string destination, CancellationToken ct)
        {
            await base.TransformRequestAsync(http, req, destination, ct);
            // Hosting platforms pick the service by host name, so send its own, not the public one.
            req.Headers.Host = null;
            // Rate limits and the audit log need the customer's address, not this service's. Replaced, never added to, so it can't be faked.
            req.Headers.Remove("X-Forwarded-For");
            req.Headers.Remove("X-Forwarded-Proto");
            if (http.Connection.RemoteIpAddress is { } ip) req.Headers.TryAddWithoutValidation("X-Forwarded-For", ip.ToString());
            req.Headers.TryAddWithoutValidation("X-Forwarded-Proto", http.Request.Scheme);
            // The gateway already worked out the restaurant from the address, which the next service doesn't see.
            req.Headers.Remove(Hosting.RestaurantMiddleware.Header);
            if (Hosting.CurrentRestaurant.Value is { } r) req.Headers.TryAddWithoutValidation(Hosting.RestaurantMiddleware.Header, r.Slug);
            req.Headers.TryAddWithoutValidation(HopHeader, "1");
        }
    }
}
