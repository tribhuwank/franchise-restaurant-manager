using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NepalBilling.Data;
using Npgsql;

namespace NepalBilling;

/// <summary>
/// Every company (taxpayer) has a PostgreSQL database of its own, so one company's bills can never show up in another's, and a company's
/// records can be backed up or handed over by themselves. The database called "billing" in the connection string only marks where they are.
/// </summary>
public sealed partial class Companies(IConfiguration cfg)
{
    readonly string root = cfg.GetConnectionString("Default") ?? throw new InvalidOperationException("Set ConnectionStrings:Default.");
    readonly ConcurrentDictionary<string, DbContextOptions<BillingDb>> open = new();
    string Prefix => new NpgsqlConnectionStringBuilder(root).Database + "_c_";

    [GeneratedRegex("^[a-z][a-z0-9]{1,23}$")]
    private static partial Regex Code();
    public static bool IsCode(string? s) => s is not null && Code().IsMatch(s);

    string Connection(string code) => new NpgsqlConnectionStringBuilder(root) { Database = Prefix + code, MaxPoolSize = 20, ConnectionIdleLifetime = 60 }.ConnectionString;

    /// <summary>The company's database. Only call it with a code from <see cref="ExistsAsync"/> or <see cref="AllAsync"/>.</summary>
    public BillingDb Open(string code) =>
        IsCode(code) ? new(open.GetOrAdd(code, c => new DbContextOptionsBuilder<BillingDb>().UseNpgsql(Connection(c)).Options)) : throw new ArgumentException("Not a company code.", nameof(code));

    async Task<NpgsqlConnection> RootAsync(CancellationToken ct = default)
    {
        var con = new NpgsqlConnection(root);
        await con.OpenAsync(ct);
        return con;
    }

    public async Task<IReadOnlyList<string>> AllAsync(CancellationToken ct = default)
    {
        await using var con = await RootAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT datname FROM pg_database WHERE starts_with(datname, $1) ORDER BY datname", con) { Parameters = { new() { Value = Prefix } } };
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var all = new List<string>();
        while (await r.ReadAsync(ct)) if (r.GetString(0)[Prefix.Length..] is var c && IsCode(c)) all.Add(c);
        return all;
    }

    public async Task<bool> ExistsAsync(string? code, CancellationToken ct = default)
    {
        if (!IsCode(code)) return false;
        if (open.ContainsKey(code!)) return true;
        await using var con = await RootAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = $1", con) { Parameters = { new() { Value = Prefix + code } } };
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    public async Task CreateAsync(string code)
    {
        if (!IsCode(code)) throw new ArgumentException("Not a company code.", nameof(code));
        await using (var con = await RootAsync())
        await using (var cmd = new NpgsqlCommand($"CREATE DATABASE \"{Prefix}{code}\"", con)) await cmd.ExecuteNonQueryAsync();
        await using var db = Open(code);
        await db.Database.MigrateAsync();
    }

    public async Task MigrateAllAsync()
    {
        foreach (var c in await AllAsync())
        {
            await using var db = Open(c);
            await db.Database.MigrateAsync();
        }
    }
}

/// <summary>Encrypts what has to be read back (the CBMS password) with a key made from Billing:SecretKey, and hashes what doesn't.</summary>
public sealed class Secrets(IConfiguration cfg)
{
    const int Nonce = 12, Tag = 16;
    readonly byte[] key = cfg["Billing:SecretKey"] is { Length: >= 32 } k
        ? HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(k), 32, info: "nepal-billing-v1"u8.ToArray())
        : throw new InvalidOperationException("Set Billing:SecretKey to a random text of at least 32 characters.");

    public string Protect(string plain)
    {
        var text = Encoding.UTF8.GetBytes(plain);
        var box = new byte[Nonce + Tag + text.Length];
        RandomNumberGenerator.Fill(box.AsSpan(0, Nonce));
        using var aes = new AesGcm(key, Tag);
        aes.Encrypt(box.AsSpan(0, Nonce), text, box.AsSpan(Nonce + Tag), box.AsSpan(Nonce, Tag));
        return Convert.ToBase64String(box);
    }

    /// <summary>Null when nothing is saved or it was encrypted with another key.</summary>
    public string? Reveal(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return null;
        try
        {
            var box = Convert.FromBase64String(stored);
            if (box.Length < Nonce + Tag) return null;
            var plain = new byte[box.Length - Nonce - Tag];
            using var aes = new AesGcm(key, Tag);
            aes.Decrypt(box.AsSpan(0, Nonce), box.AsSpan(Nonce + Tag), box.AsSpan(Nonce, Tag), plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception e) when (e is FormatException or CryptographicException) { return null; }
    }

    public static string NewToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
