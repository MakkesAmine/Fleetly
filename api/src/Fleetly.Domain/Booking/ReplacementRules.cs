using Fleetly.Domain.People;

namespace Fleetly.Domain.Booking;

/// <summary>What a reservation needs from the car that would replace the one it lost.</summary>
public sealed record ReplacementNeed(
    VehicleCategory Category, int ClassRank, Gearbox Gearbox, IReadOnlyList<DriverIdentity> Drivers,
    DateOnly Departure, DateOnly Return);

public sealed record ReplacementCandidate(
    Guid VehicleId, string Name, VehicleCategory Category, int ClassRank, long DailyRateMillimes, Gearbox Gearbox,
    int MinDriverAge, int MinLicenseYears, DateOnly OperationEndsOn, DateOnly? PapersValidUntil);

public enum ReplacementObstacle { Class, Gearbox, Driver, EndOfOperation, Papers }

public static class ReplacementRules
{
    public static bool Suits(ReplacementNeed need, ReplacementCandidate car) => Obstacle(need, car) is null;

    /// <summary>Why this car cannot replace the other, or nothing when it can.</summary>
    public static ReplacementObstacle? Obstacle(ReplacementNeed need, ReplacementCandidate car)
    {
        // The same class or better. A van only replaces a van: more expensive is not better for a family.
        if ((car.Category == VehicleCategory.Van) != (need.Category == VehicleCategory.Van) || car.ClassRank < need.ClassRank)
        {
            return ReplacementObstacle.Class;
        }

        // Someone who booked an automatic may not know how to drive a manual.
        if (need.Gearbox == Gearbox.Automatic && car.Gearbox == Gearbox.Manual)
        {
            return ReplacementObstacle.Gearbox;
        }

        if (!need.Drivers.All(driver => DriverRules.MayDrive(driver, car.MinDriverAge, car.MinLicenseYears, need.Departure)))
        {
            return ReplacementObstacle.Driver;
        }

        if (car.OperationEndsOn <= need.Return)
        {
            return ReplacementObstacle.EndOfOperation;
        }

        return car.PapersValidUntil >= need.Return ? null : ReplacementObstacle.Papers;
    }

    /// <summary>The closest car first: same class, then one step up, then the cheapest.</summary>
    public static IEnumerable<ReplacementCandidate> Order(ReplacementNeed need, IEnumerable<ReplacementCandidate> cars) =>
        cars.Where(car => Suits(need, car))
            .OrderBy(car => car.ClassRank)
            .ThenBy(car => car.Gearbox == need.Gearbox ? 0 : 1)
            .ThenBy(car => car.DailyRateMillimes)
            .ThenBy(car => car.Name, StringComparer.Ordinal);
}
