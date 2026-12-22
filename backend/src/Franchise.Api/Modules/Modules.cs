using Microsoft.AspNetCore.Builder;

namespace Franchise.Api.Modules;

/// <summary>
/// The server is made of modules. Each adds its own services and endpoints here and keeps its tables in its own schema
/// (<see cref="ModuleMap"/>). By default one program runs them all; <see cref="ModuleHosting"/> lets each run as its own service.
/// </summary>
public static class ModuleRegistry
{
    sealed record Module(string Name, Action<IServiceCollection, IConfiguration, bool> AddServices, Action<IEndpointRouteBuilder> Map);

    static readonly Module[] All =
    [
        new("Platform", Platform.PlatformModule.AddServices, Platform.PlatformModule.Map),
        new("Selling", Selling.SellingModule.AddServices, Selling.SellingModule.Map),
        new("MenuSupply", MenuSupply.MenuSupplyModule.AddServices, MenuSupply.MenuSupplyModule.Map),
        new("Finance", Finance.FinanceModule.AddServices, Finance.FinanceModule.Map),
        new("Workforce", Workforce.WorkforceModule.AddServices, Workforce.WorkforceModule.Map),
        new("Growth", Growth.GrowthModule.AddServices, Growth.GrowthModule.Map),
        new("Hotel", Hotel.HotelModule.AddServices, Hotel.HotelModule.Map),
        new("Reporting", Reporting.ReportingModule.AddServices, Reporting.ReportingModule.Map),
        new("Assistant", Assistant.AssistantModule.AddServices, Assistant.AssistantModule.Map),
    ];

    public static IEnumerable<string> Names => All.Select(m => m.Name);

    /// <summary>
    /// Every service knows every module's classes (modules still call each other's methods), but only the hosted ones run background jobs,
    /// so a job never runs twice.
    /// </summary>
    public static void AddModules(this WebApplicationBuilder builder)
    {
        var hosting = ModuleHosting.From(builder.Configuration);
        builder.Services.AddSingleton(hosting);
        builder.Services.AddHttpForwarder();
        builder.Services.AddSingleton<ModuleForwarder>();
        foreach (var m in All) m.AddServices(builder.Services, builder.Configuration, hosting.IsHosted(m.Name));
    }

    /// <summary>Adds every module's endpoints, each marked with its module so <see cref="ModuleForwarder"/> knows who answers it.</summary>
    public static void MapModules(this WebApplication app)
    {
        foreach (var m in All)
        {
            var group = app.MapGroup("");
            group.WithMetadata(new ModuleTag(m.Name));
            m.Map(group);
        }
    }
}
