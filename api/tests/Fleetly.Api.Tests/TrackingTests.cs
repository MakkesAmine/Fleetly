using System.Collections.Concurrent;
using System.Net.Http.Json;
using Fleetly.Api.Modules.Accounts;
using Fleetly.Api.Modules.Office;
using Fleetly.Api.Modules.Schedule;
using Fleetly.Api.Modules.Tracking;
using Fleetly.Api.Tests.Infrastructure;
using Fleetly.Domain;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace Fleetly.Api.Tests;

public sealed class TrackingTests(DatabaseServer server) : OfficeTest(server)
{
    private static readonly string Secret = Guid.NewGuid().ToString("N");
    private HttpClient _device = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _device = await DeviceAsync(Jasmin);
    }

    private async Task<HttpClient> DeviceAsync(SampleAgency agency)
    {
        await Database.OwnerAsync("INSERT INTO fleetly.device_key (agency_id, name, key_hash) VALUES ($1, 'Test', $2)", agency.Id, AccountEndpoints.Hash(Secret));
        var client = Api.CreateClient();
        client.DefaultRequestHeaders.Add(TrackingEndpoints.KeyHeader, $"{agency.Id:N}.{Secret}");
        return client;
    }

    private PositionInput Position(Guid vehicle, int secondsAgo = 0, int speed = 60, double longitude = 10.18, double latitude = 36.80) =>
        new(vehicle, Api.Clock.GetUtcNow().AddSeconds(-secondsAgo), longitude, latitude, speed, 90);

    private async Task<BatchResult> SendAsync(HttpClient device, params PositionInput[] positions)
    {
        using var response = await device.PostAsJsonAsync("/api/tracking/positions", new PositionBatch(positions), ApiClient.Json);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync() + Api.Errors);
        return (await response.Content.ReadFromJsonAsync<BatchResult>(ApiClient.Json))!;
    }

    private Task<long> CountAsync(string query) => Database.OwnerScalarAsync<long>($"SELECT count(*) FROM fleetly.{query}");

    [Fact]
    public async Task A_batch_sent_twice_counts_once_and_an_old_one_does_not_go_back()
    {
        var car = Jasmin.Vehicles[0];
        // A track keeps one point per 20 seconds of the clock: both points fall in the same 20 seconds, whatever the time now.
        var recent = 5 + (int)(Api.Clock.GetUtcNow().ToUnixTimeSeconds() % 20);
        PositionInput[] batch = [Position(car, recent + 5), Position(car, recent, speed: 70), Position(Jasmin.Vehicles[1], 5)];

        await SendAsync(_device, batch);
        await SendAsync(_device, batch);
        await SendAsync(_device, Position(car, 60, speed: 10));

        Assert.Equal(4L, await CountAsync("vehicle_position"));
        var map = await Admin.GetAsync<MapDto>($"{Office}/map");
        Assert.Equal(70, map.Vehicles.Single(vehicle => vehicle.Id == car).SpeedKmh);
        Assert.Equal(2, (await Admin.GetAsync<List<TrackPoint>>($"{Office}/vehicles/{car}/track?hours=1")).Count);
    }

    [Fact]
    public async Task Only_the_key_of_the_agency_opens_its_door()
    {
        var corail = await SampleAgency.CreateAsync(Database, "corail");
        var rival = await DeviceAsync(corail);
        using var nobody = Api.CreateClient();
        using var refused = await nobody.PostAsJsonAsync("/api/tracking/positions", new PositionBatch([Position(Jasmin.Vehicles[0])]), ApiClient.Json, TestContext.Current.CancellationToken);
        Assert.Equal(401, (int)refused.StatusCode);

        Assert.Equal(0, (await SendAsync(rival, Position(Jasmin.Vehicles[0]))).Saved); // the car of another agency is ignored
        Assert.Equal(0L, await CountAsync("vehicle_position"));
        Assert.Equal(1, (await SendAsync(_device, Position(Jasmin.Vehicles[0]), Position(Jasmin.Vehicles[1]) with { At = Api.Clock.GetUtcNow().AddDays(3) })).Saved);
    }

    [Fact]
    public async Task An_alert_opens_once_and_closes_when_the_car_is_back_in_order()
    {
        var car = Jasmin.Vehicles[0];
        await Admin.PostAsync<Guid>($"{Office}/zones", new GeofenceRequest("Tunis", [[10, 36.6], [10.4, 36.6], [10.4, 37], [10, 37]]));
        Assert.Equal((422, "ZONE_CROSSES"), await Admin.RefusalAsync(HttpMethod.Post, $"{Office}/zones", new GeofenceRequest("Bow", [[10, 36], [11, 37], [11, 36], [10, 37]])));

        await SendAsync(_device, Position(car, 30, speed: 140));
        await SendAsync(_device, Position(car, 25, speed: 150));
        await SendAsync(_device, Position(car, 20, speed: 90, longitude: 9.5));
        await SendAsync(_device, Position(car, 15, speed: 90, longitude: 9.4));

        var alerts = await Admin.GetAsync<List<AlertDto>>($"{Office}/alerts?all=true");
        Assert.Equal([AlertKind.Geofence, AlertKind.Speed], alerts.Select(alert => alert.Kind).Order());
        Assert.NotNull(alerts.Single(alert => alert.Kind == AlertKind.Speed).ClosedAt);
        Assert.Null(alerts.Single(alert => alert.Kind == AlertKind.Geofence).ClosedAt);
        await SendAsync(_device, Position(car, 10));
        Assert.Empty(await Admin.GetAsync<List<AlertDto>>($"{Office}/alerts"));
    }

    [Fact]
    public async Task A_rented_car_that_no_longer_moves_is_reported()
    {
        await StartAsync(Jasmin.Vehicles[0]);
        await SendAsync(_device, Position(Jasmin.Vehicles[0], speed: 0), Position(Jasmin.Vehicles[1], speed: 0));
        Api.Clock.Advance(TimeSpan.FromHours(4));
        await SendAsync(_device, Position(Jasmin.Vehicles[0], speed: 0), Position(Jasmin.Vehicles[1], speed: 0));

        // The second car is parked at the agency: nothing to say.
        Assert.Equal(Jasmin.Vehicles[0], Assert.Single(await Admin.GetAsync<List<AlertDto>>($"{Office}/alerts")).VehicleId);
    }

    private async Task<(HubConnection Connection, ConcurrentQueue<IReadOnlyList<LivePosition>> Received)> WatchAsync(ApiClient client)
    {
        // The cookie of the browser travels with the connection.
        var cookies = client.CookieHeader;
        var connection = new HubConnectionBuilder().WithUrl("http://localhost/api/live", options =>
        {
            options.HttpMessageHandlerFactory = _ => Api.Server.CreateHandler();
            options.Transports = HttpTransportType.LongPolling;
            options.Headers.Add("Cookie", cookies);
        }).Build();
        var received = new ConcurrentQueue<IReadOnlyList<LivePosition>>();
        connection.On<IReadOnlyList<LivePosition>>("Positions", received.Enqueue);
        await connection.StartAsync();
        return (connection, received);
    }

    [Fact]
    public async Task An_agency_never_receives_the_positions_of_another()
    {
        var corail = await SampleAgency.CreateAsync(Database, "corail");
        var rival = await Api.StaffAsync(corail, MemberRole.Admin);
        var (mine, positions) = await WatchAsync(Admin);
        var (theirs, others) = await WatchAsync(rival);
        await mine.InvokeAsync("Watch", "jasmin", TestContext.Current.CancellationToken);
        await theirs.InvokeAsync("Watch", "corail", TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<HubException>(() => theirs.InvokeAsync("Watch", "jasmin", TestContext.Current.CancellationToken));

        Assert.True((await SendAsync(_device, Position(Jasmin.Vehicles[0]))).Watched);

        for (var i = 0; i < 50 && positions.IsEmpty; i++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.Equal(Jasmin.Vehicles[0], Assert.Single(Assert.Single(positions)).VehicleId);
        Assert.Empty(others);
        await mine.DisposeAsync();
        await theirs.DisposeAsync();
    }

    // ------------------------------------------------------------ what happens without anyone asking

    private async Task RunAsync(Func<ScheduledWork, Task> work)
    {
        await using var scope = Api.Services.CreateAsyncScope();
        await work(scope.ServiceProvider.GetRequiredService<ScheduledWork>());
    }

    [Fact]
    public async Task Each_reminder_is_raised_exactly_once()
    {
        await Database.OwnerAsync("UPDATE fleetly.vehicle_document SET expires_on = current_date + 20 WHERE vehicle_id = $1 AND kind = 'Insurance'", Jasmin.Vehicles[0]);

        for (var day = 0; day < 25; day++)
        {
            // Twice a day, as if the server restarted, and by two servers at once.
            await Task.WhenAll(RunAsync(work => work.RemindAsync(TestContext.Current.CancellationToken)), RunAsync(work => work.RemindAsync(TestContext.Current.CancellationToken)));
            await RunAsync(work => work.RemindAsync(TestContext.Current.CancellationToken));
            Api.Clock.Advance(TimeSpan.FromDays(1));
        }

        Assert.Equal(3L, await CountAsync("alert WHERE kind = 'DocumentExpiry'")); // 30, 7 and 1 day before
        Assert.Equal(1L, await CountAsync("alert WHERE kind = 'DocumentExpiry' AND closed_at IS NULL"));
    }

    [Fact]
    public async Task Unpaid_reservations_expire_and_old_positions_disappear()
    {
        var reservation = await Jasmin.AddReservationAsync(Database, "PendingPayment");
        await SendAsync(_device, Position(Jasmin.Vehicles[0]));
        Api.Clock.Advance(TimeSpan.FromDays(15));

        await RunAsync(work => work.ExpireUnpaidAsync(TestContext.Current.CancellationToken));
        await RunAsync(work => work.CleanPositionsAsync(TestContext.Current.CancellationToken));

        Assert.Equal("Expired", await StatusOfAsync(reservation));
        Assert.Equal(0L, await CountAsync("vehicle_position"));
    }
}
