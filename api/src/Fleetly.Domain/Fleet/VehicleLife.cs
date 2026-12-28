using Fleetly.Domain.Money;

namespace Fleetly.Domain.Fleet;

/// <summary>Ages allowed by the Tunisian specifications for car rental, read from the dated rules.</summary>
public static class VehicleLife
{
    public static DateOnly OperationEnds(int fiscalPower, DateOnly firstRegisteredOn, LegalRuleBook rules, DateOnly today) =>
        firstRegisteredOn.AddMonths((int)rules.On(fiscalPower switch
        {
            <= 5 => LegalRuleCode.MaxAgeUpTo5Hp,
            6 => LegalRuleCode.MaxAge6Hp,
            _ => LegalRuleCode.MaxAgeFrom7Hp,
        }, today));

    public static void EnsureMayEnter(int fiscalPower, DateOnly firstRegisteredOn, DateOnly entersOn, LegalRuleBook rules)
    {
        var months = (int)rules.On(fiscalPower < 7 ? LegalRuleCode.EntryAgeUnder7Hp : LegalRuleCode.EntryAgeFrom7Hp, entersOn);
        if (firstRegisteredOn > entersOn)
        {
            throw new BusinessRuleException("REGISTERED_IN_FUTURE", "The first registration is after the entry date.");
        }

        if (firstRegisteredOn.AddMonths(months) < entersOn)
        {
            throw new BusinessRuleException("VEHICLE_TOO_OLD_TO_ENTER", "The vehicle is too old to join a rental fleet.",
                new Dictionary<string, object?> { ["maximumMonths"] = months });
        }
    }

    /// <summary>One year after the first registration, then every six months.</summary>
    public static DateOnly NextInspection(DateOnly firstRegisteredOn, DateOnly? lastInspection, LegalRuleBook rules, DateOnly today) =>
        lastInspection is { } last
            ? last.AddMonths((int)rules.On(LegalRuleCode.InspectionInterval, today))
            : firstRegisteredOn.AddMonths((int)rules.On(LegalRuleCode.FirstInspection, today));
}
