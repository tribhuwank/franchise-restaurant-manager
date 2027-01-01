using System.Text.RegularExpressions;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Hosting;

/// <summary>
/// Adds and lists restaurants from the command line, on the server:
/// <c>dotnet Franchise.Api.dll create-restaurant momo-house --name "Momo House" --site https://momo.example.com --country NP --outlet Patan --city Lalitpur --owner sita --owner-name "Sita Rai"</c>,
/// <c>restaurants</c>, <c>restaurant-parts momo-house Stock,Online</c> (what it has besides the outlet core; "all" or "none"), <c>pause-restaurant momo-house</c> and <c>resume-restaurant momo-house</c>.
/// The owner's password is asked for, or read from OWNER_PASSWORD.
/// </summary>
public static partial class RestaurantSetup
{
    public static readonly string[] Commands = ["create-restaurant", "restaurants", "restaurant-parts", "pause-restaurant", "resume-restaurant"];

    [GeneratedRegex("^[a-z][a-z0-9]*(-[a-z0-9]+)*$")] private static partial Regex Code();

    public static async Task<int> RunAsync(IServiceProvider services, string[] args, TextReader input, TextWriter output, string? passwordFromEnv = null)
    {
        var list = services.GetRequiredService<Restaurants>();
        if (!list.Enabled) { await output.WriteLineAsync("This server runs one restaurant. Set Restaurants__Enabled=true first (see docs/RESTAURANTS.md)."); return 2; }
        await list.EnsureTableAsync();
        var all = await list.AllAsync(fresh: true);
        switch (args[0])
        {
            case "restaurants":
                foreach (var r in all) await output.WriteLineAsync($"{r.Slug,-24} {r.Name,-28} {r.Site,-40} {(r.Active ? "active" : "paused")}  {Parts.Write(r.Has)}");
                return 0;
            case "restaurant-parts":
                if (args.Length != 3) { await output.WriteLineAsync($"Usage: restaurant-parts <code> <parts>. Parts: all, none, or some of {string.Join(", ", Parts.Each)}, with commas between them and no spaces."); return 2; }
                Part has;
                try { has = Parts.Read(args[2]); } catch (FormatException e) { await output.WriteLineAsync(e.Message); return 2; }
                if (args[1] == Restaurants.MainSlug) { await output.WriteLineAsync("For the first restaurant, set PARTS in deploy/.env and restart."); return 2; }
                if (!await list.SetPartsAsync(args[1], has)) { await output.WriteLineAsync($"There's no restaurant with the code \"{args[1]}\"."); return 1; }
                await output.WriteLineAsync($"{args[1]} now has the outlet core and: {Parts.Write(has)}. It takes up to 10 seconds to show. Nothing was deleted.");
                return 0;
            case "pause-restaurant" or "resume-restaurant":
                var slug = args.ElementAtOrDefault(1) ?? "";
                if (!await list.SetActiveAsync(slug, args[0] == "resume-restaurant")) { await output.WriteLineAsync($"There's no restaurant with the code \"{slug}\" that can be paused."); return 1; }
                await output.WriteLineAsync($"{slug} is now {(args[0] == "resume-restaurant" ? "active" : "paused")}. It takes up to 10 seconds to show.");
                return 0;
            default:
                return await CreateAsync(services, list, all, args[1..], input, output, passwordFromEnv);
        }
    }

    static async Task<int> CreateAsync(IServiceProvider services, Restaurants list, IReadOnlyList<Restaurant> all, string[] args, TextReader input, TextWriter output, string? password)
    {
        async Task<int> Stop(string why) { await output.WriteLineAsync(why); return 2; }
        var slug = args.ElementAtOrDefault(0) ?? "";
        var o = new Dictionary<string, string>();
        for (var i = 1; i < args.Length; i += 2)
        {
            if (!args[i].StartsWith("--") || i + 1 >= args.Length) return await Stop($"Didn't understand \"{args[i]}\". Use --name, --site, --country, --outlet, --city, --owner, --owner-name and --parts, each with a value.");
            o[args[i][2..]] = args[i + 1].Trim();
        }
        var missing = new[] { "name", "site", "country", "outlet", "city", "owner", "owner-name" }.Where(k => string.IsNullOrWhiteSpace(o.GetValueOrDefault(k))).ToList();
        if (missing.Count > 0) return await Stop($"Missing: {string.Join(", ", missing.Select(m => "--" + m))}.");
        if (slug.Length is < 2 or > 30 || !Code().IsMatch(slug) || slug == Restaurants.MainSlug) return await Stop("The code must be 2 to 30 small letters, digits and single dashes, starting with a letter, for example momo-house.");
        if (all.Any(r => r.Slug == slug)) return await Stop("That code is taken.");
        if (!Uri.TryCreate(o["site"], UriKind.Absolute, out var site) || site.Scheme is not ("https" or "http") || site.AbsolutePath != "/" || site.Query != "")
            return await Stop("--site must be the restaurant's own web address, for example https://momo.example.com.");
        if (list.ByHost(all, site.Host) is { } other) return await Stop($"{other.Name} already uses {site.Host}.");
        var country = o["country"].ToUpperInvariant();
        if (!Countries.All.ContainsKey(country)) return await Stop($"--country must be one of {string.Join(", ", Countries.All.Keys)}.");

        Part has;
        try { has = Parts.Read(o.GetValueOrDefault("parts")); } catch (FormatException e) { return await Stop(e.Message); }

        var r = new Restaurant(slug, o["name"], list.DatabaseFor(slug), site.GetLeftPart(UriPartial.Authority), true, has);
        using var _ = CurrentRestaurant.Use(r);
        using (var scope = services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            // Creates the database. Running the command again after a failure picks up where it stopped.
            await db.Database.MigrateAsync();
            if (!await db.Outlets.AnyAsync()) await Seed.FirstOutletAsync(db, o["outlet"], o["city"], country, o["name"]);
            if (!await db.Users.AnyAsync(u => u.Role == Roles.Owner))
            {
                var code = await OwnerSetup.RunAsync(services, [o["owner"], o["owner-name"]], input, output, password);
                if (code != 0) return code;
            }
        }
        // Listed last, so nobody reaches a half-made restaurant.
        await list.AddAsync(r);
        await output.WriteLineAsync($"{r.Name} is ready at {r.Site} (code for the phone app: {r.Slug}). Point that web address at this server.");
        return 0;
    }
}
