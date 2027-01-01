using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NepalBilling.Data;
using NepalBilling.Rules;

namespace NepalBilling.Api;

public record BranchDto(int Id, string Code, string Name, string? Address, bool Active);
public record AboutDto(string Company, string Name, string? Address, string Pan, string Version, IReadOnlyList<BranchDto> Branches, CbmsState Cbms);
public record SaveCompany(string LegalName, string? Address);
public record SaveBranch(string Code, string Name, string? Address, bool Active = true);
public record NewUser(string Username, string Name, string Role, string Password);
public record SaveUser(string Name, string Role, bool Active, string? Password);
public record NewKey(string Name, string? Branch);
public record SaveCbms(bool On, string? User, string? Password);

/// <summary>The company, its branches, people, keys, the tax department's sign-in, the log, and a copy of everything.</summary>
public static partial class Admin
{
    [GeneratedRegex("^[A-Z][A-Z0-9]{1,5}$")]
    public static partial Regex BranchCode();
    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{2,39}$")]
    public static partial Regex Username();

    static string? Text(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Length > max ? throw new BillProblem($"Keep it under {max} characters.") : s.Trim();
    static string Need(string? s, int max, string what) => Text(s, max) ?? throw new BillProblem($"{what} is needed.");

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/about", async (BillingDb db, Caller me) =>
        {
            var c = await db.Companies.AsNoTracking().SingleAsync();
            var branches = await db.Branches.AsNoTracking().Where(b => me.BranchId == null || b.Id == me.BranchId).OrderBy(b => b.Code).Select(b => new BranchDto(b.Id, b.Code, b.Name, b.Address, b.Active)).ToListAsync();
            var state = await Cbms.StateAsync(db);
            return new AboutDto(c.Code, c.LegalName, c.Address, c.Pan, App.Version, branches, me.Role == Role.Admin ? state : state with { User = null });
        }).For(Role.Admin, Role.Biller, Role.Accountant, Role.Auditor, Role.Software).WithTags("Company").WithSummary("The company and branches this key bills for");

        var g = app.MapGroup("/api/admin").ExcludeFromDescription();

        g.MapPut("/company", async (SaveCompany r, BillingDb db) =>
        {
            var c = await db.Companies.SingleAsync();
            // The PAN is fixed: another PAN is another taxpayer, with a database of its own.
            (c.LegalName, c.Address) = (Need(r.LegalName, 120, "The company's name"), Text(r.Address, 200));
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).For(Role.Admin);

        g.MapPost("/branches", async (SaveBranch r, BillingDb db) =>
        {
            var code = r.Code?.Trim().ToUpperInvariant() ?? "";
            if (!BranchCode().IsMatch(code)) throw new BillProblem("A branch code is 2 to 6 letters and digits and starts with a letter, for example KTM.");
            if (await db.Branches.AnyAsync(b => b.Code == code)) throw new BillProblem("That branch code is taken.", 409);
            db.Branches.Add(new Branch { Code = code, Name = Need(r.Name, 120, "The branch's name"), Address = Text(r.Address, 200) });
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).For(Role.Admin);

        g.MapPut("/branches/{id:int}", async (int id, SaveBranch r, BillingDb db) =>
        {
            var b = await db.Branches.FindAsync(id) ?? throw new BillProblem("There's no such branch.", 404);
            // The code stays: it's on bills already given out.
            (b.Name, b.Address, b.Active) = (Need(r.Name, 120, "The branch's name"), Text(r.Address, 200), r.Active);
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).For(Role.Admin);

        g.MapGet("/users", (BillingDb db) => db.Users.AsNoTracking().OrderBy(u => u.Username).Select(u => new { u.Id, u.Username, u.Name, u.Role, u.Active, u.MustChange }).ToListAsync()).For(Role.Admin);

        g.MapPost("/users", async (NewUser r, BillingDb db) =>
        {
            var name = r.Username?.Trim().ToLowerInvariant() ?? "";
            if (!Username().IsMatch(name)) throw new BillProblem("A user name is 3 to 40 letters, digits, dots, dashes or underscores.");
            if (!Role.People.Contains(r.Role)) throw new BillProblem("Choose what this person may do.");
            if (Passwords.Problem(r.Password, name) is { } why) throw new BillProblem(why);
            if (await db.Users.AnyAsync(u => u.Username == name)) throw new BillProblem("That user name is taken.", 409);
            db.Users.Add(new User { Username = name, Name = Need(r.Name, 80, "The person's name"), Role = r.Role, PasswordHash = Passwords.Hash(r.Password), MustChange = true });
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).For(Role.Admin);

        g.MapPut("/users/{id:int}", async (int id, SaveUser r, BillingDb db, Caller me) =>
        {
            var u = await db.Users.FindAsync(id) ?? throw new BillProblem("There's no such person.", 404);
            if (!Role.People.Contains(r.Role)) throw new BillProblem("Choose what this person may do.");
            if (id == me.UserId && (!r.Active || r.Role != Role.Admin || !string.IsNullOrEmpty(r.Password))) throw new BillProblem("You can't do this to your own sign-in. Ask another admin, or use Change password.", 409);
            var ended = u.Role != r.Role || !r.Active || !string.IsNullOrEmpty(r.Password);
            (u.Name, u.Role, u.Active) = (Need(r.Name, 80, "The person's name"), r.Role, r.Active);
            if (!string.IsNullOrEmpty(r.Password))
            {
                if (Passwords.Problem(r.Password, u.Username) is { } why) throw new BillProblem(why);
                (u.PasswordHash, u.MustChange, u.Failed, u.LockedUntil) = (Passwords.Hash(r.Password), true, 0, null);
            }
            await db.SaveChangesAsync();
            if (ended) await db.Sessions.Where(s => s.UserId == id).ExecuteDeleteAsync();
            return Results.NoContent();
        }).For(Role.Admin);

        g.MapGet("/keys", async (BillingDb db) => await (from k in db.Keys join b in db.Branches on k.BranchId equals b.Id into bs from b in bs.DefaultIfEmpty() orderby k.Id
            select new { k.Id, k.Name, Branch = b == null ? null : b.Code, k.CreatedAt, k.LastUsedAt, k.RevokedAt }).AsNoTracking().ToListAsync()).For(Role.Admin);

        g.MapPost("/keys", async (NewKey r, BillingDb db, Caller me, TimeProvider clock) =>
        {
            int? branch = null;
            if (!string.IsNullOrWhiteSpace(r.Branch)) branch = await db.Branches.Where(b => b.Code == r.Branch).Select(b => (int?)b.Id).SingleOrDefaultAsync() ?? throw new BillProblem("There's no such branch.");
            var key = $"nb_{me.Company}_{Secrets.NewToken()}";
            db.Keys.Add(new ApiKey { Name = Need(r.Name, 80, "The other program's name"), Hash = Secrets.Hash(key), BranchId = branch, CreatedAt = clock.GetUtcNow() });
            await db.SaveChangesAsync();
            return Results.Ok(new { key });
        }).For(Role.Admin);

        g.MapDelete("/keys/{id:int}", async (int id, BillingDb db, TimeProvider clock) =>
        {
            var now = clock.GetUtcNow();
            await db.Keys.Where(k => k.Id == id && k.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(k => k.RevokedAt, now));
            return Results.NoContent();
        }).For(Role.Admin);

        g.MapPut("/cbms", async (SaveCbms r, BillingDb db, Secrets secrets, TimeProvider clock, CbmsSender sender) =>
        {
            var c = await db.Companies.SingleAsync();
            if (r.On)
            {
                c.CbmsUser = Need(r.User, 80, "The CBMS user name");
                if (!string.IsNullOrEmpty(r.Password)) c.CbmsPassword = r.Password.Length > 200 ? throw new BillProblem("That password is too long.") : secrets.Protect(r.Password);
                else if (secrets.Reveal(c.CbmsPassword) is null) throw new BillProblem("The CBMS password is needed.");
                c.CbmsFrom ??= clock.GetUtcNow();
                // New details: try what's stuck again now.
                var now = clock.GetUtcNow();
                await db.Sendings.Where(s => s.SentAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.NextAt, now).SetProperty(x => x.Attempts, 0));
            }
            else c.CbmsFrom = null;
            await db.SaveChangesAsync();
            sender.Wake();
            return Results.Ok(await Cbms.StateAsync(db));
        }).For(Role.Admin);

        static IQueryable<LogEntry> LogOf(BillingDb db, string? search, DateOnly? from, DateOnly? to)
        {
            var q = db.Log.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(search)) { var s = search.Trim().ToLower(); q = q.Where(l => l.Who.ToLower().Contains(s) || l.What.ToLower().Contains(s) || l.Address == s); }
            if (from is { } f) { var at = Nepal.Start(f); q = q.Where(l => l.At >= at); }
            if (to is { } t) { var at = Nepal.Start(t.AddDays(1)); q = q.Where(l => l.At < at); }
            return q.OrderByDescending(l => l.Id);
        }
        g.MapGet("/log", async (long? before, string? search, DateOnly? from, DateOnly? to, BillingDb db) =>
            await LogOf(db, search, from, to).Where(l => before == null || l.Id < before).Take(200).ToListAsync()).For(Role.Admin, Role.Auditor);
        g.MapGet("/log.xlsx", async (string? search, DateOnly? from, DateOnly? to, BillingDb db) =>
            Excel.File(["When", "Who", "What", "From"], [.. (await LogOf(db, search, from, to).Take(100_000).ToListAsync()).Select(l => (string?[])[$"{Nepal.Local(l.At):yyyy-MM-dd HH:mm:ss}", l.Who, l.What, l.Address])], "log")).For(Role.Admin, Role.Auditor);

        // The company's own records in full, for a backup of its own or a move to other software (Procedure 2082, section 6.4).
        g.MapGet("/everything", async (BillingDb db, HttpContext http) =>
        {
            http.Response.ContentType = "application/zip";
            http.Response.Headers.ContentDisposition = $"attachment; filename=billing-{Nepal.Day(DateTimeOffset.UtcNow):yyyy-MM-dd}.zip";
            using var buffer = new MemoryStream();
            using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            {
                async Task Add<T>(string name, IQueryable<T> rows)
                {
                    await using var s = zip.CreateEntry(name + ".json").Open();
                    await JsonSerializer.SerializeAsync(s, rows.AsAsyncEnumerable(), App.Json);
                }
                await Add("company", db.Companies.Select(c => new { c.Code, c.LegalName, c.Address, c.Pan }));
                await Add("branches", db.Branches);
                await Add("bills", db.Bills.AsNoTracking().OrderBy(b => b.Id).Include(b => b.Lines).Include(b => b.CreditNotes).AsSplitQuery());
                await Add("purchases", db.Purchases.AsNoTracking().OrderBy(p => p.Id));
                await Add("people", db.Users.Select(u => new { u.Id, u.Username, u.Name, u.Role, u.Active }));
                await Add("sent-to-tax-department", db.Sendings.AsNoTracking().OrderBy(s => s.Id));
                await Add("log", db.Log.AsNoTracking().OrderBy(l => l.Id));
            }
            buffer.Position = 0;
            await buffer.CopyToAsync(http.Response.Body);
        }).For(Role.Admin);
    }
}
