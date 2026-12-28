using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Fleetly.Infrastructure;

public static class InfrastructureServices
{
    public static IServiceCollection AddFleetlyPersistence(this IServiceCollection services)
    {
        services.AddDbContext<FleetlyDb>((provider, options) => options
            .UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>())
            // Reads are the rule: tracking is asked for only where a row is about to change.
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));
        services.AddScoped<TenantSession>();
        return services;
    }
}
