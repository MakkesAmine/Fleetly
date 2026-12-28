using Fleetly.Domain.Money;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Fleetly.Api.Platform;

/// <summary>
/// What nearly every request needs and almost never changes: the agency behind a web address, its settings and the
/// legal rules. Kept in memory for a short time; the agency's own changes are visible at once on this server.
/// </summary>
internal sealed class AgencyDirectory(IMemoryCache cache, IServiceScopeFactory scopes)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    public Task<Agency?> FindAsync(string slug, CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync($"agency:{slug}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = Lifetime;
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<FleetlyDb>();
            return await db.Agencies.SingleOrDefaultAsync(agency => agency.Slug == slug, cancellationToken);
        });

    public async Task<Agency> GetAsync(string slug, CancellationToken cancellationToken) =>
        await FindAsync(slug, cancellationToken) ?? throw ApiException.NotFound("agency");

    public void Forget(string slug) => cache.Remove($"agency:{slug}");

    public async Task<LegalRuleBook> LegalRulesAsync(CancellationToken cancellationToken) =>
        (await cache.GetOrCreateAsync("legal-rules", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<FleetlyDb>();
            return new LegalRuleBook(await db.LegalRules.ToListAsync(cancellationToken));
        }))!;
}

internal static class AgencyClock
{
    public static TimeZoneInfo Zone(this Agency agency) => TimeZoneInfo.FindSystemTimeZoneById(agency.TimeZone);

    public static DateOnly LocalDay(this Agency agency, DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, agency.Zone()).DateTime);

    /// <summary>The instant of a local time of the agency.</summary>
    public static DateTimeOffset At(this Agency agency, DateOnly day, TimeOnly time)
    {
        var local = day.ToDateTime(time);
        return new DateTimeOffset(local, agency.Zone().GetUtcOffset(local));
    }
}
