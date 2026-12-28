using Fleetly.Api.Modules.Accounts;
using Fleetly.Api.Modules.Messages;
using Fleetly.Api.Modules.Office;
using Fleetly.Api.Modules.Rental;
using Fleetly.Api.Modules.Schedule;
using Fleetly.Api.Modules.Storefront;
using Fleetly.Api.Modules.Tracking;
using Fleetly.Api.Platform;
using Fleetly.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fleetly.Api;

/// <summary>The modules of the application, in one place.</summary>
internal static class ModuleRegistration
{
    public static void AddFleetly(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddFleetlyPersistence();
        services.TryAddSingleton(TimeProvider.System);
        services.AddMemoryCache();
        services.AddSingleton<AgencyDirectory>();
        services.AddScoped<CurrentAgency>();
        services.AddAccounts(configuration);
        services.AddMessages(configuration);
        services.AddSignalR();
        services.AddSingleton<LiveUpdates>();
        services.AddSingleton<CatalogCache>();
        services.AddScoped<AgencyCards>();
        services.AddScoped<SearchService>();
        services.AddScoped<InvoiceService>();
        services.AddScoped<ReservationService>();
        services.AddScoped<BookingService>();
        services.AddOffice();
        services.AddScoped<TrackingService>();
        services.AddSchedule(configuration);
    }

    public static void MapFleetlyModules(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");
        api.MapAccounts();
        api.MapStorefront();
        api.MapSite();
        api.MapCustomers();
        api.MapOffice();
        api.MapSharedContracts();
        app.MapHub<LiveHub>("/api/live").WithMetadata(new Audience("staff"));
    }
}
