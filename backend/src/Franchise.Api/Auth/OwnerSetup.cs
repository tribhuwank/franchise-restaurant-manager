using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Auth;

/// <summary>
/// Creates the first owner account on a new installation:
/// <c>dotnet Franchise.Api.dll create-owner &lt;username&gt; "&lt;Display name&gt;"</c>.
/// The password is read from the OWNER_PASSWORD environment variable or typed in, never from the command line,
/// so it doesn't end up in shell history. It refuses to run once any owner exists.
/// </summary>
public static class OwnerSetup
{
    public static async Task<int> RunAsync(IServiceProvider services, string[] args, TextReader input, TextWriter output, string? passwordFromEnv = null)
    {
        if (args.Length < 2)
        {
            await output.WriteLineAsync("Usage: create-owner <username> \"<Display name>\"   (password from OWNER_PASSWORD, or typed in)");
            return 2;
        }
        var username = args[0].Trim().ToLowerInvariant();
        var displayName = args[1].Trim();
        if (username.Length is < 3 or > 64 || !username.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '@'))
        {
            await output.WriteLineAsync("Username must be 3 to 64 letters, digits, dots, dashes, underscores or @.");
            return 2;
        }
        if (displayName.Length == 0) { await output.WriteLineAsync("A display name is required."); return 2; }

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        await db.Database.MigrateAsync();
        if (await db.Users.AnyAsync(u => u.Role == Roles.Owner))
        {
            await output.WriteLineAsync("An owner account already exists. Sign in as the owner to add more users.");
            return 1;
        }
        if (await db.Users.AnyAsync(u => u.Username == username))
        {
            await output.WriteLineAsync("That username is taken.");
            return 1;
        }

        var password = passwordFromEnv ?? Environment.GetEnvironmentVariable("OWNER_PASSWORD");
        if (string.IsNullOrEmpty(password))
        {
            await output.WriteAsync("Password for the owner: ");
            password = input == Console.In && !Console.IsInputRedirected ? ReadHidden() : await input.ReadLineAsync();
            await output.WriteAsync("Type it again: ");
            var again = input == Console.In && !Console.IsInputRedirected ? ReadHidden() : await input.ReadLineAsync();
            if (password != again) { await output.WriteLineAsync("The passwords don't match."); return 1; }
        }
        if (Passwords.Problem(password, username) is { } problem) { await output.WriteLineAsync(problem); return 1; }

        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>();
        var owner = new AppUser { Username = username, DisplayName = displayName, PasswordHash = "", Role = Roles.Owner,
            CreatedAt = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow() };
        owner.PasswordHash = hasher.HashPassword(owner, password!);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        await output.WriteLineAsync($"Owner account '{username}' created. Sign in to the head office site to add your team.");
        return 0;
    }

    static string ReadHidden()
    {
        var chars = new List<char>();
        while (true)
        {
            var k = Console.ReadKey(intercept: true);
            if (k.Key == ConsoleKey.Enter) { Console.WriteLine(); return new string([.. chars]); }
            if (k.Key == ConsoleKey.Backspace) { if (chars.Count > 0) chars.RemoveAt(chars.Count - 1); }
            else if (!char.IsControl(k.KeyChar)) chars.Add(k.KeyChar);
        }
    }
}
