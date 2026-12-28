namespace Fleetly.Domain.Fleet;

public enum DueLevel { Fine, Soon, Overdue }

/// <summary>The first threshold reached decides: distance or time.</summary>
public sealed record MaintenanceDue(int? DueKm, DateOnly? DueOn, int? RemainingKm, int? RemainingDays, DueLevel Level);

public static class MaintenanceRules
{
    private const int SoonKm = 1_000;
    private const int SoonDays = 30;

    private sealed record Interval(MaintenanceTask Task, int? Km, int? Months);

    /// <summary>Generic intervals, editable for each vehicle: the manufacturer's booklet prevails.</summary>
    public static IEnumerable<MaintenancePlan> DefaultPlan(Vehicle vehicle, int startKm, DateOnly startOn) =>
        Intervals(vehicle.Fuel, vehicle.Gearbox).Select(interval => new MaintenancePlan
        {
            AgencyId = vehicle.AgencyId,
            VehicleId = vehicle.Id,
            Task = interval.Task,
            EveryKm = interval.Km,
            EveryMonths = interval.Months,
            LastKm = startKm,
            LastDoneOn = startOn,
        });

    private static IEnumerable<Interval> Intervals(FuelType fuel, Gearbox gearbox)
    {
        yield return new(MaintenanceTask.Tyres, 40_000, 48);
        yield return new(MaintenanceTask.BrakeFluid, null, 24);
        yield return new(MaintenanceTask.BrakePads, fuel is FuelType.Electric or FuelType.Hybrid ? 60_000 : 30_000, null);
        yield return new(MaintenanceTask.CabinFilter, 15_000, 12);
        yield return new(MaintenanceTask.Coolant, null, 48);
        if (fuel is FuelType.Electric or FuelType.Hybrid)
        {
            yield return new(MaintenanceTask.BatteryCheck, null, 12);
        }

        if (fuel == FuelType.Electric)
        {
            yield break; // no engine: no oil, no spark plugs, no timing belt
        }

        yield return new(MaintenanceTask.EngineOil, fuel == FuelType.Diesel ? 15_000 : 10_000, 12);
        yield return new(MaintenanceTask.AirFilter, 30_000, 24);
        yield return new(MaintenanceTask.TimingBelt, 100_000, 60);
        if (fuel is FuelType.Petrol or FuelType.Hybrid)
        {
            yield return new(MaintenanceTask.SparkPlugs, 60_000, 48);
        }

        if (gearbox == Gearbox.Automatic)
        {
            yield return new(MaintenanceTask.GearboxOil, 60_000, 60);
        }
    }

    public static MaintenanceDue Due(MaintenancePlan plan, int odometerKm, DateOnly today)
    {
        int? dueKm = plan.EveryKm is { } km ? plan.LastKm + km : null;
        DateOnly? dueOn = plan.EveryMonths is { } months ? plan.LastDoneOn.AddMonths(months) : null;
        var remainingKm = dueKm - odometerKm;
        var remainingDays = dueOn?.DayNumber - today.DayNumber;
        var level = remainingKm <= 0 || remainingDays <= 0 ? DueLevel.Overdue
            : remainingKm <= SoonKm || remainingDays <= SoonDays ? DueLevel.Soon
            : DueLevel.Fine;
        return new MaintenanceDue(dueKm, dueOn, remainingKm, remainingDays, level);
    }
}
