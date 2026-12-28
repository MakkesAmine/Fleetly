using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Money;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Storefront;

public sealed record BusyPeriod(DateTimeOffset From, DateTimeOffset To);

public sealed record VehicleOffer(
    Guid Id, string Name, VehicleBody Body, string Paint, string? PhotoKey, int? ModelYear, FuelType Fuel, Gearbox Gearbox, int Seats,
    Guid ClassId, string ClassName, VehicleCategory Category, long DepositMillimes, int MinDriverAge, int MinLicenseYears,
    bool Free, DateTimeOffset? FreeFrom, PriceQuote Price, IReadOnlyList<BusyPeriod> Busy);

public sealed record SearchResult(DateTimeOffset From, DateTimeOffset To, DateTimeOffset WindowFrom, DateTimeOffset WindowTo, IReadOnlyList<VehicleOffer> Offers);

internal sealed class SearchService(FleetlyDb db, TenantSession session, CatalogCache catalogs, AgencyDirectory directory, TimeProvider clock)
{
    /// <summary>Shown at least. A longer rental gets a longer window: it must be seen whole.</summary>
    public const int WindowDays = 21;
    private const int DaysAfterReturn = 4;
    private const int HorizonDays = 60;

    public async Task<SearchResult> SearchAsync(
        Agency agency, DateTimeOffset from, DateTimeOffset to, DateOnly? windowStart, CancellationToken cancellationToken)
    {
        RentalPeriod.Ensure(agency, from, to, clock.GetUtcNow());
        var catalog = await catalogs.GetAsync(session, db, cancellationToken);
        var taxes = (await directory.LegalRulesAsync(cancellationToken)).TaxesOn(agency.LocalDay(clock.GetUtcNow()));

        var windowFrom = agency.At(windowStart ?? agency.LocalDay(clock.GetUtcNow()), TimeOnly.MinValue);
        var windowTo = windowFrom.AddDays(WindowDays);
        if (agency.LocalDay(to).AddDays(DaysAfterReturn) is var after && agency.At(after, TimeOnly.MinValue) > windowTo)
        {
            windowTo = agency.At(after, TimeOnly.MinValue);
        }

        var readFrom = from < windowFrom ? from : windowFrom;
        var horizon = to.AddDays(HorizonDays);
        var readTo = horizon > windowTo ? horizon : windowTo;

        // One query for the whole agency, on the (agency_id, ends_at) index.
        var busy = (await db.Bookings
                .Where(line => line.ReleasedAt == null && line.EndsAt > readFrom && line.StartsAt < readTo)
                .OrderBy(line => line.StartsAt)
                .Select(line => new { line.VehicleId, line.StartsAt, line.EndsAt })
                .ToListAsync(cancellationToken))
            .ToLookup(line => line.VehicleId, line => new BusyPeriod(line.StartsAt, line.EndsAt));

        var quotes = catalog.Classes.ToDictionary(row => row.Id, row => agency.Quote(row, from, to, taxes));
        var preparation = TimeSpan.FromMinutes(agency.PreparationMinutes);
        var today = agency.LocalDay(clock.GetUtcNow());
        var lastDay = agency.LocalDay(to);
        var offers = new List<VehicleOffer>(catalog.Vehicles.Count);
        foreach (var vehicle in catalog.Vehicles)
        {
            // Too old for a rental fleet before it comes back, or a paper is missing or expired today.
            if (vehicle.OperationEndsOn <= lastDay || vehicle.PapersValidUntil is not { } papers || papers < today)
            {
                continue;
            }

            var periods = busy[vehicle.Id].ToList();
            var free = !periods.Exists(period => period.From < to + preparation && from < period.To);
            offers.Add(new VehicleOffer(vehicle.Id, vehicle.Name, vehicle.Body, vehicle.Paint, vehicle.PhotoKey, vehicle.ModelYear, vehicle.Fuel, vehicle.Gearbox, vehicle.Seats,
                vehicle.Class.Id, vehicle.Class.Name, vehicle.Class.Category, vehicle.Class.DepositMillimes,
                vehicle.Class.MinDriverAge, vehicle.Class.MinLicenseYears, free,
                free ? null : NextFree(agency, periods, from, to - from, preparation, horizon),
                quotes[vehicle.Class.Id],
                [.. periods.Where(period => period.To > windowFrom && period.From < windowTo)]));
        }

        offers.Sort((left, right) =>
        {
            var order = right.Free.CompareTo(left.Free);
            order = order != 0 ? order : left.Price.TotalMillimes.CompareTo(right.Price.TotalMillimes);
            return order != 0 ? order : string.CompareOrdinal(left.Name, right.Name);
        });
        return new SearchResult(from, to, windowFrom, windowTo, offers);
    }

    /// <summary>The first half-hour, during opening hours, from which the car is free for the same duration.</summary>
    private static DateTimeOffset? NextFree(
        Agency agency, List<BusyPeriod> periods, DateTimeOffset from, TimeSpan duration, TimeSpan preparation, DateTimeOffset horizon)
    {
        var start = from;
        while (start < horizon)
        {
            start = agency.NextOpening(start);
            var end = start + duration + preparation;
            var blocking = periods.Find(period => period.From < end && start < period.To);
            if (blocking is null)
            {
                return start;
            }

            start = blocking.To;
        }

        return null;
    }
}

internal static class RentalPeriod
{
    public const int MaxDays = 90;
    public const int MaxMonthsAhead = 12;

    public static void Ensure(Agency agency, DateTimeOffset from, DateTimeOffset to, DateTimeOffset now)
    {
        if (to <= from.AddMinutes(59) || to > from.AddDays(MaxDays))
        {
            throw ApiException.Invalid("INVALID_PERIOD", "The return must be between one hour and 90 days after the departure.",
                new Dictionary<string, object?> { ["maximumDays"] = MaxDays });
        }

        if (from < now || from > now.AddMonths(MaxMonthsAhead))
        {
            throw ApiException.Invalid("DEPARTURE_OUT_OF_RANGE", "The departure must be in the future, within twelve months.",
                new Dictionary<string, object?> { ["maximumMonths"] = MaxMonthsAhead });
        }

        if (!agency.IsOpenAt(from) || !agency.IsOpenAt(to))
        {
            throw ApiException.Invalid("AGENCY_CLOSED", "The agency is closed at this time.", new Dictionary<string, object?>
            {
                ["opensAt"] = agency.OpensAt.ToString("HH:mm", null),
                ["closesAt"] = agency.ClosesAt.ToString("HH:mm", null),
            });
        }
    }

    public static bool IsOpenAt(this Agency agency, DateTimeOffset instant)
    {
        var time = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, agency.Zone()).DateTime);
        return time >= agency.OpensAt && time <= agency.ClosesAt;
    }

    public static DateTimeOffset NextOpening(this Agency agency, DateTimeOffset instant)
    {
        const long halfHour = TimeSpan.TicksPerMinute * 30;
        var rounded = new DateTimeOffset((instant.UtcTicks + halfHour - 1) / halfHour * halfHour, TimeSpan.Zero);
        if (agency.IsOpenAt(rounded))
        {
            return rounded;
        }

        var day = agency.LocalDay(rounded);
        var opening = agency.At(day, agency.OpensAt);
        return opening >= rounded ? opening : agency.At(day.AddDays(1), agency.OpensAt);
    }
}
