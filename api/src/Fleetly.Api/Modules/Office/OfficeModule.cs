using Fleetly.Api.Modules.Payments;
using Fleetly.Api.Modules.Tracking;
using Fleetly.Api.Platform;

namespace Fleetly.Api.Modules.Office;

internal static class OfficeModule
{
    public static void AddOffice(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<AuditLog>();
        services.AddScoped<AgencyOpening>();
        services.AddScoped<ConflictService>();
        services.AddScoped<ContractService>();
        services.AddScoped<RentalService>();
        services.AddScoped<PaymentService>();
    }

    public static void MapOffice(this IEndpointRouteBuilder api)
    {
        var office = api.MapGroup("/office/{agency}").WithTags("Back office").RequireAntiforgeryToken().ForStaff();
        var admin = api.MapGroup("/office/{agency}").WithTags("Administration").RequireAntiforgeryToken().ForStaff(adminOnly: true);
        office.MapCalendar();
        office.MapRentals();
        office.MapPayments();
        office.MapFleet(admin);
        office.MapMoney(admin);
        office.MapPeople(admin);
        api.MapTracking(office);
    }
}
