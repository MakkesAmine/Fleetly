using Fleetly.Api.Platform;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Fleetly.Api.Modules.Storefront;

/// <summary>FromMillimes: the lowest daily rate of today, taxes included. PhotoKeys: a few models of the fleet.</summary>
public sealed record AgencyCard(string Slug, string Name, string City, int Cars, long FromMillimes, IReadOnlyList<string> PhotoKeys, bool Demo);

/// <summary>What the front door says of each agency, prepared once a minute.</summary>
internal sealed class AgencyCards(
    FleetlyDb db, TenantSession session, CatalogCache catalogs, AgencyDirectory directory, IMemoryCache cache, TimeProvider clock)
{
    public async Task<List<AgencyCard>> ListAsync(CancellationToken ct) =>
        await cache.GetOrCreateAsync("agency-cards", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            var rules = await directory.LegalRulesAsync(ct);
            var cards = new List<AgencyCard>();
            // PostgreSQL shows one agency at a time, even here.
            foreach (var agency in await db.Agencies.OrderBy(row => row.Name).ToListAsync(ct))
            {
                await session.OpenPublicAsync(agency.Id, ct);
                var catalog = await catalogs.GetAsync(session, db, ct);
                await session.CommitAsync(ct);
                // Just opened: its page exists, but there is nothing to rent yet.
                if (catalog.Vehicles.Count == 0)
                {
                    continue;
                }

                var today = agency.LocalDay(clock.GetUtcNow());
                var taxes = rules.TaxesOn(today);
                var rates = catalog.Vehicles.Select(car => car.Class).Distinct().Select(row => row.RateOn(today) + taxes.DailyLevyMillimes).ToList();
                // One model of each class before the second of any; each agency starts with another class.
                var photos = catalog.Vehicles.Where(car => car.PhotoKey is not null).GroupBy(car => car.Class.Rank).OrderBy(group => group.Key)
                    .SelectMany(group => group.Select(car => car.PhotoKey!).Distinct().Select((key, place) => (key, place)))
                    .OrderBy(photo => photo.place).Select(photo => photo.key).Take(8).ToList();
                var first = photos.Count == 0 ? 0 : ((cards.Count * 2) + 1) % photos.Count;
                cards.Add(new AgencyCard(agency.Slug, agency.Name, agency.City, catalog.Vehicles.Count,
                    rates.Min() + taxes.VatOn(rates.Min()),
                    [.. photos.Skip(first), .. photos.Take(first)], agency.Demo));
            }

            return cards;
        }) ?? [];
}
