namespace Fleetly.Domain.Money;

/// <summary>One dated value of a Tunisian rule, with its source.</summary>
public sealed class LegalRule
{
    public LegalRuleCode Code { get; init; }
    public DateOnly EffectiveFrom { get; init; }
    public long Value { get; init; }
    public required string Unit { get; init; }
    public required string Source { get; init; }
}

public sealed class LegalRuleBook(IEnumerable<LegalRule> rules)
{
    private readonly ILookup<LegalRuleCode, LegalRule> _rules = rules.ToLookup(rule => rule.Code);

    /// <summary>The value in force on that day: a rule changed on the 1st does not touch the day before.</summary>
    public long On(LegalRuleCode code, DateOnly day) =>
        _rules[code].Where(rule => rule.EffectiveFrom <= day).MaxBy(rule => rule.EffectiveFrom)?.Value
        ?? throw new InvalidOperationException($"No value for {code} on {day:yyyy-MM-dd}.");

    public TaxRates TaxesOn(DateOnly day) => new(
        (int)On(LegalRuleCode.VatRate, day), On(LegalRuleCode.DailyLevy, day), On(LegalRuleCode.StampDuty, day));
}

public sealed record TaxRates(int VatRateBp, long DailyLevyMillimes, long StampMillimes)
{
    /// <summary>VAT rounded to the nearest millime, halves away from zero as on a printed invoice.</summary>
    public long VatOn(long netMillimes) => Percent(netMillimes, VatRateBp);

    public static long Percent(long amount, int basisPoints) =>
        (long)decimal.Round(amount * (decimal)basisPoints / 10_000m, 0, MidpointRounding.AwayFromZero);
}
