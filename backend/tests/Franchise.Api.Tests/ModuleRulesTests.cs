using System.Text.RegularExpressions;
using Franchise.Api.Data;
using Franchise.Api.Modules;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Tests;

/// <summary>Keeps the server's eight modules apart: who owns which table, and which other tables each module may still touch.</summary>
public class ModuleRulesTests
{
    static readonly string Api = FindApi();
    static readonly string[] ModuleNames = [.. ModuleMap.Schemas.Keys, ModuleMap.Reporting];

    static string FindApi()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Franchise.Api", "Modules"))) return Path.Combine(d.FullName, "src", "Franchise.Api");
        throw new InvalidOperationException("Can't find src/Franchise.Api from the test folder.");
    }

    static AppDb Model() => new(new DbContextOptionsBuilder<AppDb>().UseNpgsql("Host=unused").Options);

    [Fact]
    public void Every_table_has_one_owner_and_sits_in_its_schema()
    {
        using var db = Model();
        foreach (var et in db.Model.GetEntityTypes().Where(e => !e.IsOwned()))
        {
            Assert.True(ModuleMap.Owner.TryGetValue(et.ClrType.Name, out var module), $"{et.ClrType.Name} has no owning module in ModuleMap.Owner");
            Assert.Equal(ModuleMap.Schemas[module!], et.GetSchema());
        }
    }

    [Fact]
    public void Feature_code_lives_in_a_module_folder_with_its_namespace()
    {
        Assert.Equal(ModuleNames.Order(), Directory.GetDirectories(Path.Combine(Api, "Modules")).Select(Path.GetFileName).Order());
        foreach (var m in ModuleNames)
            foreach (var file in Directory.EnumerateFiles(Path.Combine(Api, "Modules", m), "*.cs", SearchOption.AllDirectories))
                Assert.Contains($"namespace Franchise.Api.Modules.{m};", File.ReadAllText(file));
        foreach (var old in new[] { "Features", "Payments", "Alerts", "Realtime" })
            Assert.False(Directory.Exists(Path.Combine(Api, old)), $"{old}/ should be inside a module");
    }

    [Fact]
    public void Modules_only_touch_other_modules_tables_through_the_listed_doors()
    {
        using var db = Model();
        var setOwner = typeof(AppDb).GetProperties()
            .Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>))
            .ToDictionary(p => p.Name, p => ModuleMap.Owner[p.PropertyType.GetGenericArguments()[0].Name]);
        var problems = new List<string>();
        foreach (var m in ModuleMap.Schemas.Keys)
        {
            var used = Directory.EnumerateFiles(Path.Combine(Api, "Modules", m), "*.cs", SearchOption.AllDirectories)
                .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"\bdb\.(\w+)").Select(x => x.Groups[1].Value))
                .Where(s => setOwner.TryGetValue(s, out var o) && o != m).ToHashSet();
            var doors = ModuleMap.Doors.GetValueOrDefault(m, []).ToHashSet();
            foreach (var s in used.Except(doors)) problems.Add($"{m} uses {setOwner[s]}'s {s} without a door. Call a {setOwner[s]} method instead, or add it to ModuleMap.Doors.");
            foreach (var s in doors.Except(used)) problems.Add($"{m} no longer uses {s}: remove it from ModuleMap.Doors.");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void Hand_written_sql_names_each_table_with_its_schema()
    {
        var bare = Directory.EnumerateFiles(Api, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"\b(?:FROM|JOIN|UPDATE|INTO)\s+""([A-Z]\w+)""").Select(m => $"{Path.GetFileName(f)}: {m.Value}"))
            .Where(m => !m.EndsWith("\"CreatedAt\""))
            .ToList();
        Assert.True(bare.Count == 0, "Tables in SQL need their schema, for example selling.\"Orders\":\n" + string.Join("\n", bare));
    }
}
