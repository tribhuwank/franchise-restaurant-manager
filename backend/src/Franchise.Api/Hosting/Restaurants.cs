using Npgsql;

namespace Franchise.Api.Hosting;

/// <summary>
/// One restaurant business on this server, with its own database. <paramref name="Site"/> is its web address (https://...), which serves its website,
/// head office and API. The first business, the one the server was set up for, is <see cref="Restaurants.MainSlug"/>.
/// </summary>
public sealed record Restaurant(string Slug, string Name, string Database, string Site, bool Active, Part Has = Part.All)
{
    public bool IsMain => Slug == Restaurants.MainSlug;
    public string Host => Uri.TryCreate(Site, UriKind.Absolute, out var u) ? u.Host.ToLowerInvariant() : "";
}

/// <summary>
/// The restaurant the running code is working for. Set once per web request (<see cref="RestaurantMiddleware"/>), and by background jobs for each
/// restaurant in turn; it follows the work through every await.
/// </summary>
public static class CurrentRestaurant
{
    static readonly AsyncLocal<Restaurant?> current = new();
    public static Restaurant? Value => current.Value;

    /// <summary>Works for this restaurant until disposed.</summary>
    public static IDisposable Use(Restaurant r)
    {
        var before = current.Value;
        current.Value = r;
        return new Reset(before);
    }

    sealed class Reset(Restaurant? before) : IDisposable { public void Dispose() => current.Value = before; }

    /// <summary>The website address for links sent to customers, without a slash at the end.</summary>
    public static string SiteUrl(IConfiguration cfg, string fallback = "http://localhost:3000") =>
        (Value is { IsMain: false } r ? r.Site : cfg["Shop:PublicUrl"] ?? fallback).TrimEnd('/');

    /// <summary>Where this restaurant's uploaded files are kept: the first business at the top of the folder, others in a folder of their own.</summary>
    public static string UploadFolder(IConfiguration cfg, IWebHostEnvironment env)
    {
        var root = Path.GetFullPath(cfg["Storage:LocalPath"] ?? Path.Combine(env.ContentRootPath, "data", "uploads"), env.ContentRootPath);
        return Value is { IsMain: false } r ? Path.Combine(root, "restaurants", r.Slug) : root;
    }
}

/// <summary>
/// The restaurants this server runs. Off by default (<c>Restaurants:Enabled</c>): then there is one restaurant and one database, as before.
/// When on, the list is kept in the first business's database (hosting."Restaurants") and read again every few seconds, so a new restaurant
/// works without a restart, in every service.
/// </summary>
public sealed class Restaurants(IConfiguration cfg, ILogger<Restaurants> log)
{
    public const string MainSlug = "main";
    static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(10);
    sealed record Snapshot(IReadOnlyList<Restaurant> All, long ReadAt);
    volatile Snapshot? snapshot;

    public bool Enabled { get; } = cfg.GetValue<bool>("Restaurants:Enabled");
    string MainConnection => cfg.GetConnectionString("Default") ?? "";
    public Restaurant Main { get; } = new(MainSlug, Domain.Brand.MainName, "", (cfg["Shop:PublicUrl"] ?? "").TrimEnd('/'), true, Parts.Read(cfg["Parts"]));

    /// <summary>
    /// The restaurant to work for now. With several restaurants, code that runs without one is a bug: stop it instead of guessing,
    /// because a wrong guess would mix two businesses' data.
    /// </summary>
    public Restaurant Current => CurrentRestaurant.Value ?? (Enabled ? throw new InvalidOperationException("No restaurant chosen for this work.") : Main);

    public string ConnectionString(Restaurant r)
    {
        if (r.IsMain) return MainConnection;
        // Each restaurant gets a small pool of its own that empties when idle, so many quiet restaurants don't use up PostgreSQL's connections.
        var b = new NpgsqlConnectionStringBuilder(MainConnection) { Database = r.Database, ConnectionIdleLifetime = 30 };
        b.MaxPoolSize = Math.Min(b.MaxPoolSize, 10);
        return b.ConnectionString;
    }

    /// <summary>Whether the first business's database can be reached. Belongs to no restaurant, so it doesn't go through AppDb.</summary>
    public async Task<bool> DatabaseAnswersAsync(CancellationToken ct)
    {
        try
        {
            await using var con = new NpgsqlConnection(MainConnection);
            await con.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand("SELECT 1", con);
            return await cmd.ExecuteScalarAsync(ct) is 1;
        }
        catch (Exception e) when (e is NpgsqlException or OperationCanceledException or TimeoutException or System.Net.Sockets.SocketException) { return false; }
    }

    /// <summary>The database name a new restaurant gets: the main one's name, then the restaurant's code.</summary>
    public string DatabaseFor(string slug) => $"{new NpgsqlConnectionStringBuilder(MainConnection).Database}_{slug.Replace('-', '_')}";

    public async Task<IReadOnlyList<Restaurant>> AllAsync(bool fresh = false, CancellationToken ct = default)
    {
        if (!Enabled) return [Main];
        var s = snapshot;
        if (!fresh && s is not null && Environment.TickCount64 - s.ReadAt < MaxAge.TotalMilliseconds) return s.All;
        try
        {
            await using var con = await OpenAsync(ct);
            await using var cmd = new NpgsqlCommand("""SELECT "Slug", "Name", "Database", "Site", "Active", "Parts" FROM hosting."Restaurants" ORDER BY "CreatedAt", "Slug" """, con);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            var all = new List<Restaurant> { Main };
            while (await r.ReadAsync(ct)) all.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetBoolean(4), Known(r.GetString(5))));
            snapshot = new(all, Environment.TickCount64);
            return all;
        }
        catch (NpgsqlException e) when (s is not null && !fresh)
        {
            log.LogWarning(e, "Couldn't refresh the list of restaurants; using the last one");
            return s.All;
        }
    }

    /// <summary>
    /// The restaurant a request is for: its code in the X-Restaurant header or "restaurant" query value (phone app, live connections, other services),
    /// otherwise the web address it was sent to. The code only chooses whose data to look at; every restaurant checks sign-in against its own accounts.
    /// </summary>
    public async Task<Restaurant?> FindAsync(HttpRequest http)
    {
        if (!Enabled) return Main;
        var all = await AllAsync(ct: http.HttpContext.RequestAborted);
        var code = http.Headers[RestaurantMiddleware.Header].FirstOrDefault() ?? http.Query["restaurant"].FirstOrDefault();
        if (!string.IsNullOrEmpty(code)) return all.FirstOrDefault(r => r.Slug.Equals(code, StringComparison.OrdinalIgnoreCase));
        return ByHost(all, http.Host.Host);
    }

    public Restaurant? ByHost(IReadOnlyList<Restaurant> all, string host)
    {
        host = host.ToLowerInvariant();
        return all.FirstOrDefault(r => !r.IsMain && r.Host == host) ?? (MainHosts().Contains(host) ? Main : null);
    }

    IEnumerable<string> MainHosts() => new[] { Main.Host, Uri.TryCreate(cfg["Payments:PublicBaseUrl"], UriKind.Absolute, out var api) ? api.Host.ToLowerInvariant() : "" }
        .Concat((cfg["Restaurants:MainHosts"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(h => h.ToLowerInvariant()))
        .Where(h => h != "");

    /// <summary>Runs a background job for each active restaurant in turn. One restaurant's failure never stops the next one's.</summary>
    public async Task ForEachAsync(string job, Func<Task> work, CancellationToken ct)
    {
        foreach (var r in (await AllAsync(ct: ct)).Where(r => r.Active))
        {
            using var _ = CurrentRestaurant.Use(r);
            try { await work(); }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "{Job} failed for {Restaurant}", job, r.Slug); }
        }
    }

    async Task<NpgsqlConnection> OpenAsync(CancellationToken ct = default)
    {
        var con = new NpgsqlConnection(MainConnection);
        await con.OpenAsync(ct);
        return con;
    }

    public async Task EnsureTableAsync()
    {
        await using var con = await OpenAsync();
        await using var cmd = new NpgsqlCommand("""
            CREATE SCHEMA IF NOT EXISTS hosting;
            CREATE TABLE IF NOT EXISTS hosting."Restaurants" (
              "Slug" text PRIMARY KEY, "Name" text NOT NULL, "Database" text NOT NULL UNIQUE, "Site" text NOT NULL UNIQUE,
              "Active" boolean NOT NULL DEFAULT true, "CreatedAt" timestamptz NOT NULL DEFAULT now());
            ALTER TABLE hosting."Restaurants" ADD COLUMN IF NOT EXISTS "Parts" text NOT NULL DEFAULT 'all';
            """, con);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task AddAsync(Restaurant r)
    {
        await using var con = await OpenAsync();
        await using var cmd = new NpgsqlCommand("""INSERT INTO hosting."Restaurants" ("Slug", "Name", "Database", "Site", "Active", "Parts") VALUES ($1, $2, $3, $4, $5, $6)""", con)
        { Parameters = { new() { Value = r.Slug }, new() { Value = r.Name }, new() { Value = r.Database }, new() { Value = r.Site }, new() { Value = r.Active }, new() { Value = Parts.Write(r.Has) } } };
        await cmd.ExecuteNonQueryAsync();
        snapshot = null;
    }

    /// <summary>A name written by hand or by a newer version must not close every restaurant: that one gets everything until it's put right.</summary>
    Part Known(string parts)
    {
        try { return Parts.Read(parts); }
        catch (FormatException e) { log.LogError("{Why}", e.Message); return Part.All; }
    }

    public Task<bool> SetActiveAsync(string slug, bool active) => SetAsync("Active", slug, active);
    public Task<bool> SetPartsAsync(string slug, Part has) => SetAsync("Parts", slug, Parts.Write(has));

    async Task<bool> SetAsync(string column, string slug, object value)
    {
        await using var con = await OpenAsync();
        await using var cmd = new NpgsqlCommand($"""UPDATE hosting."Restaurants" SET "{column}" = $2 WHERE "Slug" = $1""", con) { Parameters = { new() { Value = slug }, new() { Value = value } } };
        var n = await cmd.ExecuteNonQueryAsync();
        snapshot = null;
        return n > 0;
    }
}

/// <summary>Finds which restaurant a request is for before anything reads its data.</summary>
public static class RestaurantMiddleware
{
    public const string Header = "X-Restaurant";

    public static async Task InvokeAsync(HttpContext http, RequestDelegate next)
    {
        // Health and certificate checks belong to no restaurant.
        if (http.GetEndpoint()?.Metadata.GetMetadata<Modules.ModuleTag>() is null) { await next(http); return; }
        var r = await http.RequestServices.GetRequiredService<Restaurants>().FindAsync(http.Request);
        if (r is not { Active: true })
        {
            await (r is null ? Results.Problem("There's no restaurant at this address.", statusCode: StatusCodes.Status404NotFound)
                : Results.Problem("This restaurant's account is paused.", statusCode: StatusCodes.Status403Forbidden)).ExecuteAsync(http);
            return;
        }
        using var _ = CurrentRestaurant.Use(r);
        await next(http);
    }
}
