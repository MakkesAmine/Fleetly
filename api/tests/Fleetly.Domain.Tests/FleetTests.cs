using Fleetly.Domain.Booking;
using Fleetly.Domain.Fleet;
using Fleetly.Domain.Money;
using Fleetly.Domain.People;

namespace Fleetly.Domain.Tests;

public sealed class FleetTests
{
    private static readonly LegalRuleBook Rules = new(new (LegalRuleCode Code, long Value)[]
    {
        (LegalRuleCode.MaxAgeUpTo5Hp, 42), (LegalRuleCode.MaxAge6Hp, 60), (LegalRuleCode.MaxAgeFrom7Hp, 84),
        (LegalRuleCode.EntryAgeUnder7Hp, 3), (LegalRuleCode.EntryAgeFrom7Hp, 12),
        (LegalRuleCode.FirstInspection, 12), (LegalRuleCode.InspectionInterval, 6),
    }.Select(rule => new LegalRule { Code = rule.Code, EffectiveFrom = new(2020, 1, 1), Value = rule.Value, Unit = "", Source = "" }));

    private static readonly DateOnly Today = new(2027, 1, 14);

    [Theory]
    [InlineData(4, "2029-07-10")]
    [InlineData(5, "2029-07-10")]
    [InlineData(6, "2031-01-10")]
    [InlineData(7, "2033-01-10")]
    [InlineData(11, "2033-01-10")]
    public void The_end_of_operation_depends_on_the_fiscal_power(int power, string expected) =>
        Assert.Equal(DateOnly.Parse(expected, null), VehicleLife.OperationEnds(power, new(2026, 1, 10), Rules, Today));

    [Fact]
    public void A_small_car_older_than_three_months_cannot_enter()
    {
        VehicleLife.EnsureMayEnter(5, Today.AddMonths(-3), Today, Rules);

        var refusal = Assert.Throws<BusinessRuleException>(() =>
            VehicleLife.EnsureMayEnter(5, Today.AddMonths(-3).AddDays(-1), Today, Rules));

        Assert.Equal("VEHICLE_TOO_OLD_TO_ENTER", refusal.Code);
        VehicleLife.EnsureMayEnter(7, Today.AddMonths(-12), Today, Rules);
    }

    private static Vehicle Car(FuelType fuel, Gearbox gearbox) => new()
    {
        Name = "Test",
        Plate = "000 TU 0001",
        Paint = "#FFFFFF",
        Fuel = fuel,
        Gearbox = gearbox,
    };

    [Fact]
    public void An_electric_car_needs_neither_oil_nor_spark_plugs()
    {
        var tasks = MaintenanceRules.DefaultPlan(Car(FuelType.Electric, Gearbox.Automatic), 0, Today).Select(plan => plan.Task).ToArray();

        Assert.DoesNotContain(MaintenanceTask.EngineOil, tasks);
        Assert.DoesNotContain(MaintenanceTask.SparkPlugs, tasks);
        Assert.DoesNotContain(MaintenanceTask.TimingBelt, tasks);
        Assert.Contains(MaintenanceTask.BatteryCheck, tasks);
        Assert.Contains(MaintenanceTask.Tyres, tasks);
    }

    [Fact]
    public void A_diesel_has_no_spark_plugs_and_an_automatic_has_gearbox_oil()
    {
        var manual = MaintenanceRules.DefaultPlan(Car(FuelType.Diesel, Gearbox.Manual), 0, Today).Select(plan => plan.Task).ToArray();
        var automatic = MaintenanceRules.DefaultPlan(Car(FuelType.Petrol, Gearbox.Automatic), 0, Today).Select(plan => plan.Task).ToArray();

        Assert.DoesNotContain(MaintenanceTask.SparkPlugs, manual);
        Assert.DoesNotContain(MaintenanceTask.GearboxOil, manual);
        Assert.Contains(MaintenanceTask.SparkPlugs, automatic);
        Assert.Contains(MaintenanceTask.GearboxOil, automatic);
    }

    [Theory]
    [InlineData(8_000, 0, DueLevel.Fine)]
    [InlineData(9_000, 0, DueLevel.Soon)]     // 1,000 km left
    [InlineData(10_000, 0, DueLevel.Overdue)]
    [InlineData(100, 340, DueLevel.Soon)]     // the date comes first
    [InlineData(100, 366, DueLevel.Overdue)]
    public void The_first_threshold_reached_decides(int odometer, int days, DueLevel expected)
    {
        var plan = new MaintenancePlan { Task = MaintenanceTask.EngineOil, EveryKm = 10_000, EveryMonths = 12, LastKm = 0, LastDoneOn = Today };

        Assert.Equal(expected, MaintenanceRules.Due(plan, odometer, Today.AddDays(days)).Level);
    }

    private static ReplacementCandidate Candidate(string name, VehicleCategory category, int rank, Gearbox gearbox = Gearbox.Manual) =>
        new(Guid.NewGuid(), name, category, rank, rank * 50_000, gearbox, 21, 2, Today.AddYears(2), Today.AddMonths(6));

    private static ReplacementNeed Need(Gearbox gearbox = Gearbox.Manual, VehicleCategory category = VehicleCategory.Sedan, int rank = 3) =>
        new(category, rank, gearbox, [new(Today.AddYears(-30), Today.AddYears(-8))], Today, Today.AddDays(5));

    [Fact]
    public void A_replacement_is_the_same_class_first_then_better_and_never_worse()
    {
        ReplacementCandidate[] cars =
        [
            Candidate("SUV", VehicleCategory.Suv, 5), Candidate("City", VehicleCategory.City, 1), Candidate("Sedan", VehicleCategory.Sedan, 3),
        ];

        Assert.Equal(["Sedan", "SUV"], ReplacementRules.Order(Need(), cars).Select(car => car.Name));
    }

    [Fact]
    public void An_automatic_is_never_replaced_by_a_manual()
    {
        Assert.False(ReplacementRules.Suits(Need(Gearbox.Automatic), Candidate("A", VehicleCategory.Sedan, 3)));
        Assert.True(ReplacementRules.Suits(Need(Gearbox.Automatic), Candidate("B", VehicleCategory.Sedan, 3, Gearbox.Automatic)));
        Assert.True(ReplacementRules.Suits(Need(), Candidate("C", VehicleCategory.Sedan, 3, Gearbox.Automatic)));
    }

    [Fact]
    public void A_van_only_replaces_a_van()
    {
        Assert.False(ReplacementRules.Suits(Need(), Candidate("Van", VehicleCategory.Van, 9)));
        Assert.False(ReplacementRules.Suits(Need(category: VehicleCategory.Van, rank: 2), Candidate("SUV", VehicleCategory.Suv, 5)));
    }

    [Fact]
    public void A_replacement_must_suit_the_drivers_and_stay_legal_until_the_return()
    {
        var car = Candidate("Sedan", VehicleCategory.Sedan, 3);
        var young = Need() with { Drivers = [new(Today.AddYears(-20), Today.AddYears(-2))] };

        Assert.False(ReplacementRules.Suits(young, car));
        Assert.False(ReplacementRules.Suits(Need(), car with { PapersValidUntil = Today.AddDays(4) }));
        Assert.False(ReplacementRules.Suits(Need(), car with { PapersValidUntil = null }));
        Assert.False(ReplacementRules.Suits(Need(), car with { OperationEndsOn = Today.AddDays(5) }));
    }

    [Fact]
    public void Age_is_counted_on_the_day_of_departure()
    {
        var driver = new DriverIdentity(new(2006, 1, 15), new(2024, 6, 1));

        Assert.False(DriverRules.MayDrive(driver, 21, 2, new(2027, 1, 14)));
        Assert.True(DriverRules.MayDrive(driver, 21, 2, new(2027, 1, 15)));
    }
}
