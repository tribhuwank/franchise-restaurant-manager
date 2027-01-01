using Franchise.Api.Hosting;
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
        Rota.Map(app.In(Part.Staff));
        PayrollEndpoints.Map(app);
        Ops.Map(app);
        Training.Map(app.In(Part.Staff));
        EquipmentCare.Map(app.In(Part.Staff));
        ShiftSwaps.Map(app.In(Part.Staff));
        FoodSafety.Map(app.In(Part.Staff));
    }
}
