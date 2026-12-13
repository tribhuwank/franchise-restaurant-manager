using Microsoft.AspNetCore.Builder;

namespace Franchise.Api.Modules;

/// <summary>
/// The server is one program made of seven modules. Each adds its own services and endpoints here,
/// keeps its tables in its own schema (<see cref="ModuleMap"/>), and could later be moved into its own service.
/// </summary>
public static class ModuleRegistry
{
    public static void AddModules(this WebApplicationBuilder builder)
    {
        var (s, c) = (builder.Services, builder.Configuration);
        Platform.PlatformModule.AddServices(s, c);
        Selling.SellingModule.AddServices(s, c);
        MenuSupply.MenuSupplyModule.AddServices(s, c);
        Finance.FinanceModule.AddServices(s, c);
        Workforce.WorkforceModule.AddServices(s, c);
        Growth.GrowthModule.AddServices(s, c);
        Reporting.ReportingModule.AddServices(s, c);
    }

    public static void MapModules(this WebApplication app)
    {
        Platform.PlatformModule.Map(app);
        Selling.SellingModule.Map(app);
        MenuSupply.MenuSupplyModule.Map(app);
        Finance.FinanceModule.Map(app);
        Workforce.WorkforceModule.Map(app);
        Growth.GrowthModule.Map(app);
        Reporting.ReportingModule.Map(app);
    }
}
