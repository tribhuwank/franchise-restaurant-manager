using Franchise.Api.Domain;

namespace Franchise.Api.Modules.Workforce;

/// <summary>Staff, rota, clock-in and payroll, training, operations checklists and equipment.</summary>
public static class WorkforceModule
{
    public static void AddServices(IServiceCollection s, IConfiguration config, bool hosted)
    {
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        People.Map(app);
        Rota.Map(app);
        PayrollEndpoints.Map(app);
        Ops.Map(app);
        Training.Map(app);
        EquipmentCare.Map(app);
        ShiftSwaps.Map(app);
        FoodSafety.Map(app);
    }
}
