using Fleetly.Domain.Money;

namespace Fleetly.Domain.Tests;

public sealed class PriceTests
{
    private static readonly TimeZoneInfo Tunis = TimeZoneInfo.FindSystemTimeZoneById("Africa/Tunis");
    private static readonly TaxRates Taxes = new(1900, 2_000, 1_000);

    private static DateTimeOffset At(int month, int day, int hour, int minute = 0) =>
        new(2027, month, day, hour, minute, 0, TimeSpan.FromHours(1));

    private static PriceQuote Quote(DateTimeOffset from, DateTimeOffset to, params DailyRateRule[] rules) =>
        PriceCalculator.Quote(from, to, Tunis, 30, 100_000, rules, Taxes);

    [Fact]
    public void Three_days_at_100_dinars_cost_365_140()
    {
        var quote = Quote(At(1, 15, 9), At(1, 18, 9));

        Assert.Equal(3, quote.Days);
        Assert.Equal(300_000, quote.RentalMillimes);
        Assert.Equal(6_000, quote.LevyMillimes);
        Assert.Equal(58_140, quote.VatMillimes);
        Assert.Equal(1_000, quote.StampMillimes);
        Assert.Equal(365_140, quote.TotalMillimes);
    }

    [Theory]
    [InlineData(9, 0, 1)]   // one hour is a day
    [InlineData(9, 30, 1)]
    [InlineData(33, 30, 1)] // 24 h 30: inside the tolerance
    [InlineData(33, 31, 2)]
    [InlineData(57, 30, 2)]
    [InlineData(57, 31, 3)]
    public void A_started_day_is_due_after_the_tolerance(int hours, int minutes, int days)
    {
        var start = At(1, 15, 0);
        var end = start.AddHours(hours).AddMinutes(minutes);

        Assert.Equal(days, PriceCalculator.BilledDays(start.AddHours(9), end, 30));
    }

    [Fact]
    public void Each_day_takes_the_rate_of_its_season_and_of_its_weekday()
    {
        var weekend = new DailyRateRule(new(2027, 1, 1), new(2027, 12, 31), 32 + 64, 130_000, Priority: 1);
        var holidays = new DailyRateRule(new(2027, 1, 17), new(2027, 1, 31), 127, 160_000, Priority: 2);

        // Friday 15, Saturday 16, then Sunday 17 which is both a week-end and a holiday
        var quote = Quote(At(1, 15, 9), At(1, 18, 9), weekend, holidays);

        Assert.Equal([new RateLine(1, 100_000), new RateLine(1, 130_000), new RateLine(1, 160_000)], quote.Rates);
    }

    [Fact]
    public void Days_are_counted_in_the_time_zone_of_the_agency()
    {
        // 23:30 UTC on Friday is already Saturday in Tunis
        var weekend = new DailyRateRule(new(2027, 1, 1), new(2027, 12, 31), 32 + 64, 130_000, 1);
        var start = new DateTimeOffset(2027, 1, 15, 23, 30, 0, TimeSpan.Zero);

        Assert.Equal(130_000, Quote(start, start.AddHours(10), weekend).RentalMillimes);
    }

    [Fact]
    public void Vat_rounds_half_a_millime_up()
    {
        Assert.Equal(1, new TaxRates(5000, 0, 0).VatOn(1));
        Assert.Equal(10, new TaxRates(1900, 0, 0).VatOn(50)); // 9.5
    }

    [Fact]
    public void A_rule_applies_from_its_date_and_not_before()
    {
        var book = new LegalRuleBook(
        [
            new() { Code = LegalRuleCode.DailyLevy, EffectiveFrom = new(2000, 1, 1), Value = 0, Unit = "", Source = "" },
            new() { Code = LegalRuleCode.DailyLevy, EffectiveFrom = new(2026, 1, 1), Value = 2_000, Unit = "", Source = "" },
        ]);

        Assert.Equal(0, book.On(LegalRuleCode.DailyLevy, new(2025, 12, 31)));
        Assert.Equal(2_000, book.On(LegalRuleCode.DailyLevy, new(2026, 1, 1)));
    }

    [Fact]
    public void Cancelling_early_returns_everything()
    {
        var quote = Quote(At(1, 15, 9), At(1, 18, 9));

        var refund = CancellationPolicy.Refund(quote, At(1, 15, 9), At(1, 13, 9), new(48, 3000), quote.TotalMillimes);

        Assert.Equal(quote.TotalMillimes, refund.TotalMillimes);
    }

    [Fact]
    public void Cancelling_late_keeps_a_share_of_the_rental_and_its_vat()
    {
        var quote = Quote(At(1, 15, 9), At(1, 18, 9));

        var refund = CancellationPolicy.Refund(quote, At(1, 15, 9), At(1, 13, 10), new(48, 3000), quote.TotalMillimes);

        Assert.Equal(210_000, refund.NetMillimes);
        Assert.Equal(6_000, refund.LevyMillimes);
        Assert.Equal(41_040, refund.VatMillimes); // 58,140 - 19 % of the 90 dinars kept
        Assert.Equal(0, refund.StampMillimes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1_000)]
    [InlineData(1_001)]
    [InlineData(50_000)]
    [InlineData(107_099)]
    [InlineData(108_100)]
    [InlineData(183_000)]
    [InlineData(365_140)]
    public void A_cancellation_never_leaves_a_debt(long received)
    {
        var quote = Quote(At(1, 15, 9), At(1, 18, 9));

        var refund = CancellationPolicy.Refund(quote, At(1, 15, 9), At(1, 15, 8), new(48, 3000), received);

        var kept = quote.TotalMillimes - refund.TotalMillimes;
        Assert.Equal(received <= 1_000 ? 0 : Math.Min(received, 108_100), kept); // 90 of rental, its VAT, and the stamp
        Assert.All(new[] { refund.NetMillimes, refund.LevyMillimes, refund.VatMillimes, refund.StampMillimes }, part => Assert.True(part >= 0));
    }

    [Theory]
    [InlineData(PaymentPlan.Full, 365_140, 365_140)]
    [InlineData(PaymentPlan.Half, 365_140, 183_000)] // 182.570 rounded up to a whole dinar
    [InlineData(PaymentPlan.Half, 366_000, 183_000)]
    [InlineData(PaymentPlan.Half, 1, 1)]
    public void Half_is_an_amount_somebody_can_pay(PaymentPlan plan, long total, long expected) =>
        Assert.Equal(expected, Advance.Of(plan, total));

    [Theory]
    [InlineData("99 000 0000000000001 13", "99000000000000000113")]
    [InlineData("99000000000000000113", "99000000000000000113")]
    [InlineData("99000000000000000114", null)] // wrong key
    [InlineData("99000000000000001013", null)] // two digits swapped
    [InlineData("9900000000000000011", null)]
    [InlineData("TN5999000000000000000113", null)]
    public void The_key_of_an_account_number_catches_typing_mistakes(string typed, string? expected) =>
        Assert.Equal(expected, Rib.Read(typed));

    [Fact]
    public void A_cancellation_by_the_agency_is_always_fully_refunded()
    {
        var quote = Quote(At(1, 15, 9), At(1, 18, 9));

        var refund = CancellationPolicy.Refund(quote, At(1, 15, 9), At(1, 15, 8), new(48, 3000), quote.TotalMillimes, agencyFault: true);

        Assert.Equal(quote.TotalMillimes, refund.TotalMillimes);
    }

    [Theory]
    [InlineData(9, 30, 0)]
    [InlineData(9, 31, 1)]
    [InlineData(33, 31, 2)]
    public void A_late_return_costs_a_day_after_the_tolerance(int hour, int minute, int lateDays)
    {
        var quote = Quote(At(1, 15, 9), At(1, 18, 9));
        var returned = At(1, 18, 0).AddHours(hour).AddMinutes(minute);

        var bill = ReturnSettlement.Compute(quote, At(1, 18, 9), returned, 30, 8, 8, 18_000, Taxes);

        Assert.Equal(lateDays, bill.LateDays);
        Assert.Equal(lateDays == 0, bill.TotalMillimes == 0);
    }

    [Fact]
    public void Missing_fuel_is_billed_and_extra_fuel_is_not_refunded()
    {
        var quote = Quote(At(1, 15, 9), At(1, 18, 9));

        var less = ReturnSettlement.Compute(quote, At(1, 18, 9), At(1, 18, 9), 30, 8, 6, 18_000, Taxes);
        var more = ReturnSettlement.Compute(quote, At(1, 18, 9), At(1, 18, 9), 30, 4, 6, 18_000, Taxes);

        Assert.Equal(36_000 + 6_840 + 1_000, less.TotalMillimes);
        Assert.True(more.IsEmpty);
    }
}
