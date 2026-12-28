using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Fleet;
using Fleetly.Domain.Money;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Fleetly.Api.Modules.Storefront;

internal sealed record CatalogClass(
    Guid Id, string Name, VehicleCategory Category, int Rank, long DailyRateMillimes, long DepositMillimes,
    int MinDriverAge, int MinLicenseYears, IReadOnlyList<DailyRateRule> Rules)
{
    public long RateOn(DateOnly day) => PriceCalculator.RateOn(day, DailyRateMillimes, Rules);
}

internal sealed record CatalogVehicle(
    Guid Id, string Name, string Plate, VehicleBody Body, string Paint, string? PhotoKey, int? ModelYear, FuelType Fuel, Gearbox Gearbox, int Seats,
    DateOnly OperationEndsOn, DateOnly? PapersValidUntil, CatalogClass Class);

internal sealed record FleetCatalog(IReadOnlyList<CatalogClass> Classes, IReadOnlyList<CatalogVehicle> Vehicles);

/// <summary>
/// Cars, classes and rates change a few times a day but are read by every search: kept in memory for a short time.
/// Never used to decide: a booking reads the row again, and the calendar constraint has the last word.
/// </summary>
internal sealed class CatalogCache(IMemoryCache cache)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    public async Task<FleetCatalog> GetAsync(TenantSession session, FleetlyDb db, CancellationToken cancellationToken) =>
        (await cache.GetOrCreateAsync(Key(session.AgencyId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = Lifetime;
            return await LoadAsync(db, cancellationToken);
        }))!;

    /// <summary>After the commit only: before it, another request could cache the old rates again.</summary>
    public void ForgetAfterCommit(TenantSession session)
    {
        var key = Key(session.AgencyId);
        session.AfterCommit(_ =>
        {
            cache.Remove(key);
            return Task.CompletedTask;
        });
    }

    private static string Key(Guid agencyId) => $"catalog:{agencyId}";

    private static async Task<FleetCatalog> LoadAsync(FleetlyDb db, CancellationToken cancellationToken)
    {
        var rules = (await db.PricingRules.ToListAsync(cancellationToken)).ToLookup(rule => rule.ClassId);
        var classes = (await db.Classes.OrderBy(row => row.Rank).ThenBy(row => row.Name).ToListAsync(cancellationToken))
            .Select(row => new CatalogClass(row.Id, row.Name, row.Category, row.Rank, row.DailyRateMillimes, row.DepositMillimes,
                row.MinDriverAge, row.MinLicenseYears,
                [.. rules[row.Id].Select(rule => new DailyRateRule(rule.StartsOn, rule.EndsOn, rule.Weekdays, rule.DailyRateMillimes, rule.Priority))]))
            .ToList();
        var byId = classes.ToDictionary(row => row.Id);
        var vehicles = await db.Vehicles.Where(vehicle => vehicle.Status == VehicleStatus.Active).OrderBy(vehicle => vehicle.Name)
            .ToListAsync(cancellationToken);
        return new FleetCatalog(classes, [.. vehicles.Select(vehicle => new CatalogVehicle(vehicle.Id, vehicle.Name, vehicle.Plate,
            vehicle.Body, vehicle.Paint, vehicle.PhotoKey, vehicle.ModelYear, vehicle.Fuel, vehicle.Gearbox, vehicle.Seats, vehicle.OperationEndsOn, vehicle.PapersValidUntil, byId[vehicle.ClassId]))]);
    }
}

internal static class Quoting
{
    public static PriceQuote Quote(this Agency agency, CatalogClass vehicleClass, DateTimeOffset from, DateTimeOffset to, TaxRates taxes) =>
        PriceCalculator.Quote(from, to, agency.Zone(), agency.LateToleranceMinutes, vehicleClass.DailyRateMillimes, vehicleClass.Rules, taxes);
}
