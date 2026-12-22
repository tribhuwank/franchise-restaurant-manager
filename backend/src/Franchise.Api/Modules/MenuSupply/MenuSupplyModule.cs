using Franchise.Api.Domain;

namespace Franchise.Api.Modules.MenuSupply;

/// <summary>Central menu, AR menu, recipes and costing, stock, suppliers, waste, central kitchen and Ready to Cook.</summary>
public static class MenuSupplyModule
{
    public static void AddServices(IServiceCollection s, IConfiguration config, bool hosted)
    {
        if (hosted) s.AddHostedService<ReorderSweeper>();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        Menu.Map(app);
        Inventory.Map(app);
        Suppliers.Map(app);
        ArMenu.Map(app);
        Costing.Map(app);
        CentralKitchen.Map(app);
        ReadyToCook.Map(app);
        Procurement.Map(app);
    }
}
