namespace Fleetly.Domain.Fleet;

/// <summary>
/// The categories every agency starts with: a car always belongs to one. The amounts are only a starting point, in
/// thousandths of a dinar: the administrator changes them in the Prices page.
/// </summary>
public static class StarterClasses
{
    public const string Economy = "Économique";
    public const string City = "Citadine";
    public const string Electric = "Électrique";
    public const string Sedan = "Berline";
    public const string Suv = "SUV compact";
    public const string LargeSuv = "SUV familial";
    public const string Minibus = "Minibus 9 places";

    public static IReadOnlyList<VehicleClass> For(Guid agencyId) =>
    [
        New(agencyId, Economy, VehicleCategory.City, 1, 75_000, 800_000, 21, 2),
        New(agencyId, City, VehicleCategory.City, 2, 95_000, 1_000_000, 21, 2),
        New(agencyId, Electric, VehicleCategory.Electric, 3, 130_000, 1_500_000, 23, 2),
        New(agencyId, Sedan, VehicleCategory.Sedan, 4, 120_000, 1_200_000, 23, 2),
        New(agencyId, Suv, VehicleCategory.Suv, 5, 155_000, 1_500_000, 23, 2),
        New(agencyId, LargeSuv, VehicleCategory.Suv, 6, 240_000, 2_500_000, 25, 3),
        New(agencyId, Minibus, VehicleCategory.Van, 9, 290_000, 3_000_000, 25, 3),
    ];

    private static VehicleClass New(Guid agencyId, string name, VehicleCategory category, int rank, long rate, long deposit, int age, int license) => new()
    {
        AgencyId = agencyId,
        Name = name,
        Category = category,
        Rank = rank,
        DailyRateMillimes = rate,
        DepositMillimes = deposit,
        MinDriverAge = age,
        MinLicenseYears = license,
    };
}
