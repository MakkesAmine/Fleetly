namespace Fleetly.Domain.Money;

/// <summary>A season or week-end rate. Weekdays is a bit mask: Monday 1, Tuesday 2, … Sunday 64.</summary>
public sealed record DailyRateRule(DateOnly StartsOn, DateOnly EndsOn, int Weekdays, long DailyRateMillimes, int Priority)
{
    public bool AppliesOn(DateOnly day) =>
        day >= StartsOn && day <= EndsOn && (Weekdays & WeekdayBit(day.DayOfWeek)) != 0;

    public static int WeekdayBit(DayOfWeek day) => 1 << (((int)day + 6) % 7);
}

public sealed record RateLine(int Days, long DailyRateMillimes)
{
    public long NetMillimes => Days * DailyRateMillimes;
}

/// <summary>A complete price. Stored with the reservation: later rate changes never touch it.</summary>
public sealed record PriceQuote(
    int Days,
    IReadOnlyList<RateLine> Rates,
    long RentalMillimes,
    long LevyPerDayMillimes,
    long LevyMillimes,
    int VatRateBp,
    long VatMillimes,
    long StampMillimes,
    long TotalMillimes);

public static class PriceCalculator
{
    /// <summary>Started periods of 24 hours, with a tolerance, and never less than one day.</summary>
    public static int BilledDays(DateTimeOffset startsAt, DateTimeOffset endsAt, int toleranceMinutes) =>
        Math.Max(1, (int)Math.Ceiling((endsAt - startsAt - TimeSpan.FromMinutes(toleranceMinutes)).TotalDays));

    /// <summary>The rate of one day: the season with the highest priority, or the base rate.</summary>
    public static long RateOn(DateOnly day, long baseDailyRateMillimes, IEnumerable<DailyRateRule> rules) => Find(Order(rules), day, baseDailyRateMillimes);

    private static DailyRateRule[] Order(IEnumerable<DailyRateRule> rules) =>
        [.. rules.OrderByDescending(rule => rule.Priority).ThenByDescending(rule => rule.StartsOn)];

    private static long Find(DailyRateRule[] ordered, DateOnly day, long baseRate) =>
        Array.Find(ordered, rule => rule.AppliesOn(day))?.DailyRateMillimes ?? baseRate;

    public static PriceQuote Quote(
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        TimeZoneInfo timeZone,
        int toleranceMinutes,
        long baseDailyRateMillimes,
        IEnumerable<DailyRateRule> rules,
        TaxRates taxes)
    {
        var days = BilledDays(startsAt, endsAt, toleranceMinutes);
        var firstDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(startsAt, timeZone).DateTime);
        var ordered = Order(rules);

        var rates = new List<RateLine>();
        for (var i = 0; i < days; i++)
        {
            var day = firstDay.AddDays(i);
            var rate = Find(ordered, day, baseDailyRateMillimes);
            if (rates.Count > 0 && rates[^1].DailyRateMillimes == rate)
            {
                rates[^1] = rates[^1] with { Days = rates[^1].Days + 1 };
            }
            else
            {
                rates.Add(new RateLine(1, rate));
            }
        }

        var rental = rates.Sum(line => line.NetMillimes);
        var levy = days * taxes.DailyLevyMillimes;
        var vat = taxes.VatOn(rental + levy);
        return new PriceQuote(days, rates, rental, taxes.DailyLevyMillimes, levy, taxes.VatRateBp, vat,
            taxes.StampMillimes, rental + levy + vat + taxes.StampMillimes);
    }
}
