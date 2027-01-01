using Franchise.Api.Hosting;
using Franchise.Api.Domain;

namespace Franchise.Api.Modules.MenuSupply;

/// <summary>Central menu, AR menu, recipes and costing, stock and counts, suppliers, waste, central kitchen and Ready to Cook.</summary>
public static class MenuSupplyModule
{
    public static void AddServices(IServiceCollection s, IConfiguration config, bool hosted)
    {
        if (hosted) s.AddHostedService<ReorderSweeper>();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        Menu.Map(app);
        DishPhotos.Map(app);
        Inventory.Map(app.In(Part.Stock));
        Suppliers.Map(app.In(Part.Stock));
        StockCounts.Map(app.In(Part.Stock));
        ArMenu.Map(app);
        Costing.Map(app.In(Part.Stock));
        CentralKitchen.Map(app.In(Part.Franchise));
        ReadyToCook.Map(app.In(Part.Franchise));
        Procurement.Map(app.In(Part.Stock));
    }
}
