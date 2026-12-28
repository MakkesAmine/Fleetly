using Fleetly.Api.Modules.Office;
using Fleetly.Api.Modules.Storefront;
using Fleetly.Api.Tests.Infrastructure;
using Fleetly.Domain;

namespace Fleetly.Api.Tests;

public sealed class FleetAndMoneyTests(DatabaseServer server) : OfficeTest(server)
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(1));

    private NewVehicleRequest NewCar(FuelType fuel = FuelType.Petrol, int power = 5, int ageInMonths = 2) => new(
        Jasmin.ClassId, "Brand new", $"555 TU {power}{ageInMonths}", VehicleBody.Hatch, "#35B4F2", fuel, Gearbox.Manual, 5, power, Today.AddMonths(-ageInMonths), 100, "renault-clio", 2026);

    [Fact]
    public async Task A_new_car_is_sold_only_once_its_four_papers_are_there()
    {
        var id = await Admin.PostAsync<Guid>($"{Office}/vehicles", NewCar());
        var visitor = await Api.VisitorAsync();
        var search = $"/api/agencies/jasmin/offers?from={Uri.EscapeDataString(At(5, 9).ToString("O"))}&to={Uri.EscapeDataString(At(8, 9).ToString("O"))}";

        Assert.DoesNotContain((await visitor.GetAsync<SearchResult>(search)).Offers, offer => offer.Id == id);
        foreach (var kind in Enum.GetValues<VehicleDocumentKind>())
        {
            await Admin.PostAsync<string>($"{Office}/vehicles/{id}/papers", new PaperRequest(kind, "REF-1", Today.AddDays(-1), Today.AddMonths(6)));
        }

        Assert.Contains((await visitor.GetAsync<SearchResult>(search)).Offers, offer => offer.Id == id);
        var car = await Admin.GetAsync<VehicleDetail>($"{Office}/vehicles/{id}");
        Assert.Equal(Today.AddMonths(6), car.Vehicle.PapersValidUntil);
        Assert.Contains(car.Plan, plan => plan.Task == MaintenanceTask.EngineOil);
    }

    [Fact]
    public async Task The_law_and_the_engine_decide()
    {
        Assert.Equal((422, "VEHICLE_TOO_OLD_TO_ENTER"), await Admin.RefusalAsync(HttpMethod.Post, $"{Office}/vehicles", NewCar(ageInMonths: 60)));
        var electric = await Admin.PostAsync<Guid>($"{Office}/vehicles", NewCar(FuelType.Electric));

        var tasks = (await Admin.GetAsync<VehicleDetail>($"{Office}/vehicles/{electric}")).Plan.Select(plan => plan.Task).ToList();

        Assert.DoesNotContain(MaintenanceTask.EngineOil, tasks);
        Assert.DoesNotContain(MaintenanceTask.SparkPlugs, tasks);
        Assert.Equal((422, "TASK_NOT_FOR_THIS_CAR"), await Admin.RefusalAsync(HttpMethod.Post, $"{Office}/vehicles/{electric}/maintenance",
            new MaintenanceRequest([MaintenanceTask.EngineOil], Today, 200, 1, "", "", null)));
    }

    [Fact]
    public async Task A_car_is_not_sold_under_the_feet_of_a_customer()
    {
        var car = Jasmin.Vehicles[0];
        var booked = await BookAsync(car, At(5, 9), At(8, 9));

        Assert.Equal((409, "VEHICLE_HAS_RESERVATIONS"), await Admin.RefusalAsync(HttpMethod.Post, $"{Office}/vehicles/{car}/leave", new LeaveRequest(VehicleStatus.Sold)));
        await Admin.PostAsync<long>($"{Office}/reservations/{booked.Reservation.Id}/cancellation", new CancelRequest("The customer called"));
        var result = await Admin.PostAsync<LeaveResult>($"{Office}/vehicles/{car}/leave", new LeaveRequest(VehicleStatus.Sold));

        Assert.Equal((2, 20L), (result.FleetLeft, result.LegalMinimum));
        Assert.Equal((404, "NOT_FOUND"), await Admin.RefusalAsync(HttpMethod.Post, $"{Office}/reservations", new DeskBookingRequest(car, At(5, 9), At(8, 9), "fr", null, Sami), Guid.NewGuid()));
    }

    [Fact]
    public async Task Work_done_resets_the_plan_and_becomes_an_expense()
    {
        var id = await Admin.PostAsync<Guid>($"{Office}/vehicles", NewCar());

        await Admin.PostAsync<string>($"{Office}/vehicles/{id}/maintenance",
            new MaintenanceRequest([MaintenanceTask.EngineOil, MaintenanceTask.CabinFilter], Today, 9_800, 210_000, "Garage", "", null));

        var car = await Admin.GetAsync<VehicleDetail>($"{Office}/vehicles/{id}");
        Assert.Equal(19_800, car.Plan.Single(plan => plan.Task == MaintenanceTask.EngineOil).Due.DueKm);
        Assert.Equal((210_000, 9_800), (car.Money!.CostMillimes, car.Vehicle.OdometerKm));
        Assert.Equal(210_000, car.Logs.Sum(log => log.CostMillimes)); // one bill, not one per task
    }

    [Fact]
    public async Task What_a_car_brings_in_is_for_the_administrator()
    {
        var employee = await Api.StaffAsync(Jasmin, email: "desk@example.test");
        var url = $"{Office}/vehicles/{Jasmin.Vehicles[0]}";

        Assert.NotNull((await Admin.GetAsync<VehicleDetail>(url)).Money);
        Assert.Null((await employee.GetAsync<VehicleDetail>(url)).Money);
    }

    [Fact]
    public async Task The_dashboard_matches_a_calculation_by_hand()
    {
        var running = await StartAsync(Jasmin.Vehicles[0]);
        Api.Clock.Advance(TimeSpan.FromDays(3));
        await ReturnAsync(running.Reservation.Id, fuel: 6);
        var cancelled = await BookAsync(Jasmin.Vehicles[1], At(5, 9), At(8, 9));
        await Admin.PostAsync<long>($"{Office}/reservations/{cancelled.Reservation.Id}/cancellation", new CancelRequest("No reason"));
        await Admin.PostAsync<Guid>($"{Office}/expenses", new ExpenseRequest(ExpenseCategory.Rent, 1_200_000, DateOnly.FromDateTime(At(0, 12).DateTime), "Office", null));

        // The invoices of the test may fall on two months: the year is what matters here.
        var figures = await Admin.GetAsync<DashboardDto>($"{Office}/dashboard");

        // 300 of rental + 36 of fuel; the cancelled rental and its credit note balance out.
        Assert.Equal(336_000, figures.Year.Sum(month => month.RevenueMillimes));
        Assert.Equal(1_200_000, figures.ExpensesMillimes);
        Assert.InRange(figures.Occupancy, 0.0001, 1);
        Assert.Equal(12, figures.Year.Count);
    }

    [Fact]
    public async Task The_register_is_journaled_and_safe_for_a_spreadsheet()
    {
        var start = At(1, 9);
        var booked = await BookAsync(Jasmin.Vehicles[0], start, start.AddDays(3), Sami with { FullName = "=HYPERLINK(\"http://evil\")" });
        Api.Clock.Advance(start - Api.Clock.GetUtcNow());
        await DepartAsync(booked.Reservation.Id);
        var day = DateOnly.FromDateTime(start.DateTime);

        var csv = await Admin.GetAsync<string>($"{Office}/register?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}");

        Assert.Contains("\"'=HYPERLINK(\"\"http://evil\"\")\"", csv, StringComparison.Ordinal);
        Assert.Contains("365,140", csv, StringComparison.Ordinal);
        Assert.Contains((await Admin.GetAsync<JournalPage>($"{Office}/journal")).Items, entry => entry.Action == "register.exported");
    }

    [Fact]
    public async Task A_new_season_changes_the_next_quotes()
    {
        var day = DateOnly.FromDateTime(At(5, 9).DateTime);
        await Admin.PostAsync<Guid>($"{Office}/classes/{Jasmin.ClassId}/rules", new PricingRuleRequest("Season", day, day, 127, 150_000, 5));
        var visitor = await Api.VisitorAsync();

        var result = await visitor.GetAsync<SearchResult>(
            $"/api/agencies/jasmin/offers?from={Uri.EscapeDataString(At(5, 9).ToString("O"))}&to={Uri.EscapeDataString(At(8, 9).ToString("O"))}");

        Assert.Equal([(1, 150_000L), (2, 100_000L)], result.Offers[0].Price.Rates.Select(rate => (rate.Days, rate.DailyRateMillimes)));
    }
}
