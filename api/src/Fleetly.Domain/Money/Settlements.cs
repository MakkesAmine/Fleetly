namespace Fleetly.Domain.Money;

public sealed record CancellationTerms(int FreeHours, int LateFeeBp);

/// <summary>What goes back to the customer, split the way the credit note needs it.</summary>
public sealed record CancellationRefund(long NetMillimes, long LevyMillimes, long VatMillimes, long StampMillimes)
{
    public long TotalMillimes => NetMillimes + LevyMillimes + VatMillimes + StampMillimes;
}

public static class CancellationPolicy
{
    /// <summary>
    /// Free until the agency's limit, then a share of the rental is kept. The levy is always returned (no day was
    /// rented), and the stamp only with a full refund. The agency never keeps more than it received: a cancellation
    /// leaves no debt.
    /// </summary>
    public static CancellationRefund Refund(
        PriceQuote quote, DateTimeOffset startsAt, DateTimeOffset now, CancellationTerms terms, long receivedMillimes, bool agencyFault = false)
    {
        var free = agencyFault || now <= startsAt.AddHours(-terms.FreeHours) || receivedMillimes <= quote.StampMillimes;
        if (free)
        {
            return new CancellationRefund(quote.RentalMillimes, quote.LevyMillimes, quote.VatMillimes, quote.StampMillimes);
        }

        var kept = TaxRates.Percent(quote.RentalMillimes, terms.LateFeeBp);
        var keptVat = TaxRates.Percent(kept, quote.VatRateBp);
        var most = receivedMillimes - quote.StampMillimes;
        if (kept + keptVat > most)
        {
            kept = (long)decimal.Floor(most * 10_000m / (10_000 + quote.VatRateBp));
            keptVat = most - kept;
        }

        return new CancellationRefund(quote.RentalMillimes - kept, quote.LevyMillimes, quote.VatMillimes - keptVat, 0);
    }
}

/// <summary>What the return adds to the bill, compared with the state written in the contract.</summary>
public sealed record ReturnSettlement(
    int LateDays, long LateDailyRateMillimes, int MissingFuelEighths, long FuelFeeMillimes,
    long NetMillimes, long LevyMillimes, long VatMillimes, long StampMillimes)
{
    public long TotalMillimes => NetMillimes + LevyMillimes + VatMillimes + StampMillimes;

    public bool IsEmpty => LateDays == 0 && MissingFuelEighths == 0;

    public static ReturnSettlement Compute(
        PriceQuote quote, DateTimeOffset promisedReturn, DateTimeOffset actualReturn, int toleranceMinutes,
        int fuelOut, int fuelIn, long fuelFeeMillimes, TaxRates taxes)
    {
        var late = actualReturn - promisedReturn - TimeSpan.FromMinutes(toleranceMinutes);
        var lateDays = late > TimeSpan.Zero ? (int)Math.Ceiling(late.TotalDays) : 0;
        var lateRate = quote.Rates[^1].DailyRateMillimes;
        var missing = Math.Max(0, fuelOut - fuelIn);
        if (lateDays == 0 && missing == 0)
        {
            return new ReturnSettlement(0, lateRate, 0, fuelFeeMillimes, 0, 0, 0, 0);
        }

        var net = lateDays * lateRate + missing * fuelFeeMillimes;
        var levy = lateDays * taxes.DailyLevyMillimes;
        return new ReturnSettlement(lateDays, lateRate, missing, fuelFeeMillimes, net, levy,
            taxes.VatOn(net + levy), taxes.StampMillimes);
    }
}
