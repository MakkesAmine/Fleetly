using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Fleetly.Api.Modules.Storefront;

public sealed record AgencyProfile(
    string Slug, string Name, string LegalName, string Address, string City, string TaxId, string Phone, string Email,
    string TimeZone, TimeOnly OpensAt, TimeOnly ClosesAt, DateOnly Today, int PreparationMinutes, int LateToleranceMinutes,
    int HoldHours, bool AcceptsTransfer, int FreeCancellationHours, int LateCancellationFeeBp, long FuelFeeMillimes, int MaxRentalDays,
    string TermsFr, string TermsEn, bool Demo);

internal static class StorefrontEndpoints
{
    public static void MapStorefront(this IEndpointRouteBuilder api)
    {
        api.MapGet("/agencies", ListAgencies).WithTags("Storefront").WithMetadata(new Audience("anyone"));

        var agency = api.MapGroup("/agencies/{agency}").WithTags("Storefront").ForVisitors();
        agency.MapGet("", GetProfile);
        agency.MapGet("/offers", Search).RequireRateLimiting(RateLimits.Search);
    }

    private static async Task<Ok<List<AgencyCard>>> ListAgencies(AgencyCards cards, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "public, max-age=60";
        return TypedResults.Ok(await cards.ListAsync(ct));
    }

    private static async Task<Ok<AgencyProfile>> GetProfile(
        CurrentAgency current, FleetlyDb db, TimeProvider clock, HttpContext http, CancellationToken ct)
    {
        var agency = current.Value;
        var terms = await db.Terms.OrderByDescending(row => row.Version).FirstAsync(ct);
        http.Response.Headers.CacheControl = "no-cache"; // new opening hours and terms apply at once
        return TypedResults.Ok(new AgencyProfile(agency.Slug, agency.Name, agency.LegalName, agency.Address, agency.City, agency.TaxId,
            agency.Phone, agency.Email, agency.TimeZone, agency.OpensAt, agency.ClosesAt, agency.LocalDay(clock.GetUtcNow()),
            agency.PreparationMinutes, agency.LateToleranceMinutes, agency.HoldHours, agency.AcceptsTransfer, agency.FreeCancellationHours,
            agency.LateCancellationFeeBp, agency.FuelFeeMillimes, RentalPeriod.MaxDays, terms.BodyFr, terms.BodyEn, agency.Demo));
    }

    /// <summary>Every car of the agency for these dates, free ones first, with its complete price.</summary>
    private static async Task<Ok<SearchResult>> Search(
        DateTimeOffset from, DateTimeOffset to, DateOnly? window, CurrentAgency current, SearchService search, CancellationToken ct) =>
        TypedResults.Ok(await search.SearchAsync(current.Value, from, to, window, ct));
}
