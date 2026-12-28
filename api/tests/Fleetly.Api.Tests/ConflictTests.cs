using Fleetly.Api.Modules.Office;
using Fleetly.Api.Tests.Infrastructure;
using Fleetly.Domain;

namespace Fleetly.Api.Tests;

/// <summary>A car breaks down or comes back late: its next customers are moved, all together or not at all.</summary>
public sealed class ConflictTests(DatabaseServer server) : OfficeTest(server)
{
    private Guid Broken => Jasmin.Vehicles[0];

    private Task<ImpactPreview> PreviewAsync(DateTimeOffset from, DateTimeOffset to) =>
        Admin.PostAsync<ImpactPreview>($"{Office}/vehicles/{Broken}/impact", new ImpactRequest(from, to));

    private Task<(int Status, string Code)> BlockRefusedAsync(DateTimeOffset from, DateTimeOffset to, params Resolution[] resolutions) =>
        Admin.RefusalAsync(HttpMethod.Post, $"{Office}/vehicles/{Broken}/blocks", new BlockRequest(BookingKind.Damage, from, to, "Breakdown", null, resolutions));

    private Task<string> BlockAsync(DateTimeOffset from, DateTimeOffset to, params Resolution[] resolutions) =>
        Admin.PostAsync<string>($"{Office}/vehicles/{Broken}/blocks", new BlockRequest(BookingKind.Damage, from, to, "Breakdown", null, resolutions));

    private Task<long> LinesAsync(string condition = "true") => Database.OwnerScalarAsync<long>(
        $"SELECT count(*) FROM fleetly.vehicle_booking WHERE released_at IS NULL AND {condition}");

    [Fact]
    public async Task A_breakdown_proposes_a_car_for_each_customer_and_moves_them_together()
    {
        var first = await BookAsync(Broken, At(5, 9), At(8, 9));
        var second = await BookAsync(Broken, At(9, 9), At(12, 9));
        var other = await BookAsync(Jasmin.Vehicles[1], At(5, 9), At(8, 9));

        var impact = await PreviewAsync(At(4, 9), At(20, 9));

        Assert.Equal([first.Reservation.Id, second.Reservation.Id], impact.Affected.Select(row => row.Reservation.Id));
        Assert.Equal(Jasmin.Vehicles[2], impact.Affected[0].ProposedVehicleId); // the second car is taken on these days
        Assert.All(impact.Affected, row => Assert.DoesNotContain(row.Options, car => car.VehicleId == Broken));

        await BlockAsync(At(4, 9), At(20, 9), [.. impact.Affected.Select(row => new Resolution(row.Reservation.Id, row.ProposedVehicleId))]);

        Assert.Equal(Jasmin.Vehicles[2], await VehicleOfAsync(first.Reservation.Id));
        Assert.Equal(Jasmin.Vehicles[1], await VehicleOfAsync(other.Reservation.Id));
        Assert.Equal(1L, await LinesAsync($"vehicle_id = '{Broken}'"));
        Assert.Equal(2L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.customer_message WHERE kind = 'VehicleChanged'"));
        Assert.Equal(first.Reservation.TotalMillimes, await Database.OwnerScalarAsync<long>(
            "SELECT total_millimes FROM fleetly.reservation WHERE id = $1", first.Reservation.Id));
    }

    [Fact]
    public async Task One_wrong_choice_undoes_everything()
    {
        var first = await BookAsync(Broken, At(5, 9), At(8, 9));
        var second = await BookAsync(Broken, At(9, 9), At(12, 9));
        await BookAsync(Jasmin.Vehicles[1], At(9, 9), At(12, 9));

        // The first choice is good, the second car is already taken.
        Assert.Equal((409, "VEHICLE_TAKEN"), await BlockRefusedAsync(At(4, 9), At(20, 9),
            new Resolution(first.Reservation.Id, Jasmin.Vehicles[2]), new Resolution(second.Reservation.Id, Jasmin.Vehicles[1])));

        Assert.Equal(Broken, await VehicleOfAsync(first.Reservation.Id));
        Assert.Equal(3L, await LinesAsync());
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.customer_message WHERE kind = 'VehicleChanged'"));
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>("SELECT count(*) FROM fleetly.audit_log WHERE action = 'reservation.moved'"));
    }

    [Fact]
    public async Task Two_customers_cannot_receive_the_same_car_on_the_same_days()
    {
        // Two reservations of the broken car cannot overlap, but both can be sent to one car whose preparation is too short.
        var first = await BookAsync(Broken, At(5, 9), At(8, 9));
        var second = await BookAsync(Broken, At(8, 11), At(10, 9));

        await BlockAsync(At(4, 9), At(20, 9), new Resolution(first.Reservation.Id, Jasmin.Vehicles[1]), new Resolution(second.Reservation.Id, Jasmin.Vehicles[1]));

        Assert.Equal(2L, await LinesAsync($"vehicle_id = '{Jasmin.Vehicles[1]}'"));
    }

    [Fact]
    public async Task The_list_must_be_the_real_one()
    {
        var first = await BookAsync(Broken, At(5, 9), At(8, 9));

        Assert.Equal((409, "IMPACT_CHANGED"), await BlockRefusedAsync(At(4, 9), At(20, 9)));
        Assert.Equal((409, "IMPACT_CHANGED"), await BlockRefusedAsync(At(4, 9), At(20, 9),
            new Resolution(first.Reservation.Id, Jasmin.Vehicles[1]), new Resolution(first.Reservation.Id, Jasmin.Vehicles[2])));
        Assert.Equal((409, "IMPACT_CHANGED"), await BlockRefusedAsync(At(4, 9), At(20, 9), new Resolution(Guid.NewGuid(), Jasmin.Vehicles[1])));
    }

    [Fact]
    public async Task Without_a_car_the_agency_cancels_and_gives_everything_back_even_the_day_before()
    {
        var booked = await BookAsync(Broken, At(1, 9), At(4, 9), paid: 200_000);

        await BlockAsync(At(1, 8), At(20, 9), new Resolution(booked.Reservation.Id, null));

        Assert.Equal("Cancelled", await StatusOfAsync(booked.Reservation.Id));
        var account = (await Admin.GetAsync<OfficeReservationDetail>($"{Office}/reservations/{booked.Reservation.Id}")).Account;
        Assert.Equal((0, 200_000), (account.DueMillimes, account.ReceivedMillimes));
    }

    [Fact]
    public async Task A_car_that_does_not_suit_is_neither_proposed_nor_accepted()
    {
        var booked = await BookAsync(Broken, At(5, 9), At(8, 9));
        await Database.OwnerAsync("UPDATE fleetly.vehicle_document SET expires_on = current_date + 6 WHERE vehicle_id = $1 AND kind = 'Insurance'", Jasmin.Vehicles[1]);
        await Database.OwnerAsync("UPDATE fleetly.vehicle SET operation_ends_on = current_date + 6 WHERE id = $1", Jasmin.Vehicles[2]);

        var impact = await PreviewAsync(At(4, 9), At(20, 9));

        Assert.Empty(impact.Affected[0].Options);
        Assert.Null(impact.Affected[0].ProposedVehicleId);
        Assert.Equal((409, "UNSUITABLE_VEHICLE"), await BlockRefusedAsync(At(4, 9), At(20, 9), new Resolution(booked.Reservation.Id, Jasmin.Vehicles[1])));
    }

    [Fact]
    public async Task A_car_already_off_the_road_is_not_blocked_twice_for_the_same_days()
    {
        await BlockAsync(At(1, 8), At(4, 18));

        var impact = await PreviewAsync(At(3, 8), At(9, 18));
        Assert.Equal((At(1, 8), At(4, 18)), (impact.AlreadyBlocked!.From, impact.AlreadyBlocked.To));
        Assert.Equal((409, "CAR_ALREADY_BLOCKED"), await BlockRefusedAsync(At(3, 8), At(9, 18)));

        Assert.Null((await PreviewAsync(At(4, 18), At(9, 18))).AlreadyBlocked);
        await BlockAsync(At(4, 18), At(9, 18));
    }

    [Fact]
    public async Task A_car_with_a_customer_cannot_be_blocked_before_they_get_another()
    {
        var running = await StartAsync(Broken);
        var now = Api.Clock.GetUtcNow();

        var impact = await PreviewAsync(now, now.AddDays(5));
        Assert.Equal(running.Reservation.Id, impact.OnTheRoad?.Id);
        Assert.Equal((409, "CAR_ON_THE_ROAD"), await BlockRefusedAsync(now, now.AddDays(5)));

        var car = (await Admin.GetAsync<List<ReplacementOption>>($"{Office}/reservations/{running.Reservation.Id}/substitutes"))[0];
        var changed = await Admin.PostAsync<OfficeReservationDetail>($"{Office}/reservations/{running.Reservation.Id}/substitution",
            new SubstitutionRequest(car.VehicleId, 20_100, 6, 20_050, 8, "Breakdown", Paper));

        Assert.Equal(car.VehicleId, changed.Reservation.VehicleId);
        Assert.Equal(["Contract", "Amendment", "Invoice"], changed.Documents.Select(row => row.Kind));
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        now = Api.Clock.GetUtcNow();
        await BlockAsync(now, now.AddDays(5)); // straight to the workshop: the preparation of the old rental gives way
        // The fuel is compared with the second car, not with the first.
        Assert.Equal(0, (await ReturnAsync(running.Reservation.Id, km: 20_300, fuel: 8)).SupplementMillimes);
    }

    [Fact]
    public async Task A_late_customer_pushes_the_next_one_to_another_car()
    {
        var running = await StartAsync(Broken, days: 3);
        var next = await BookAsync(Broken, At(3, 12), At(6, 12));
        var url = $"{Office}/reservations/{running.Reservation.Id}/lateness";
        var expected = At(3, 18);

        var impact = await Admin.PostAsync<ImpactPreview>($"{url}/impact", new ImpactRequest(expected, expected));
        Assert.Equal(next.Reservation.Id, Assert.Single(impact.Affected).Reservation.Id);

        await Admin.PostAsync<string>(url, new LatenessRequest(expected, [new Resolution(next.Reservation.Id, impact.Affected[0].ProposedVehicleId)]));

        Assert.NotEqual(Broken, await VehicleOfAsync(next.Reservation.Id));
        Assert.Equal((409, "VEHICLE_TAKEN"), await MoveRefusedAsync(next.Reservation.Id, Broken));
    }

    private Task<(int Status, string Code)> MoveRefusedAsync(Guid reservation, Guid vehicle) =>
        Admin.RefusalAsync(HttpMethod.Put, $"{Office}/reservations/{reservation}/vehicle", new MoveRequest(vehicle));

    [Fact]
    public async Task Dragging_a_reservation_moves_it_and_a_taken_car_refuses_it()
    {
        var booked = await BookAsync(Broken, At(5, 9), At(8, 9));
        await BookAsync(Jasmin.Vehicles[1], At(7, 9), At(9, 9));

        Assert.Equal((409, "VEHICLE_TAKEN"), await MoveRefusedAsync(booked.Reservation.Id, Jasmin.Vehicles[1]));
        await Admin.PutAsync<string>($"{Office}/reservations/{booked.Reservation.Id}/vehicle", new MoveRequest(Jasmin.Vehicles[2]));

        Assert.Equal(Jasmin.Vehicles[2], await VehicleOfAsync(booked.Reservation.Id));
        Assert.Equal(1L, await LinesAsync($"vehicle_id = '{Jasmin.Vehicles[2]}'"));
    }

    [Fact]
    public async Task Twenty_employees_drag_reservations_to_one_car_and_one_succeeds()
    {
        var extra = Enumerable.Range(0, 8).Select(_ => Guid.CreateVersion7()).ToList();
        for (var i = 0; i < extra.Count; i++)
        {
            await Jasmin.AddVehicleAsync(Database, extra[i], Jasmin.ClassId, $"Extra {i}", $"{900 + i} TU 0001");
        }

        var booked = new List<Guid>();
        foreach (var vehicle in extra)
        {
            booked.Add((await BookAsync(vehicle, At(5, 9), At(8, 9))).Reservation.Id);
        }

        var answers = await Task.WhenAll(booked.Select(id =>
            Admin.SendAsync(HttpMethod.Put, $"{Office}/reservations/{id}/vehicle", new MoveRequest(Broken))));

        Assert.Equal(1, answers.Count(answer => answer.IsSuccessStatusCode));
        Assert.Equal(1L, await LinesAsync($"vehicle_id = '{Broken}'"));
        Assert.Equal(8L, await LinesAsync());
    }
}
