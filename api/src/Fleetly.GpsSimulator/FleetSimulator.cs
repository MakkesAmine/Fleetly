using System.Net.Http.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fleetly.GpsSimulator;

internal sealed class SimulatorOptions
{
    public Uri Api { get; set; } = new("http://localhost:5080");

    /// <summary>One file per agency: its key.</summary>
    public string KeysDirectory { get; set; } = "/run/fleetly/gps";
}

internal sealed record TrackedVehicle(Guid Id, bool OnTheRoad, double? Longitude, double? Latitude, DateTimeOffset? At);

internal sealed record TrackingOrders(string City, bool Watched, IReadOnlyList<TrackedVehicle> Vehicles);

internal sealed record Position(Guid VehicleId, DateTimeOffset At, double Longitude, double Latitude, int SpeedKmh, int Heading);

internal sealed record PositionBatch(IReadOnlyList<Position> Positions);

internal sealed record BatchResult(int Saved, bool Watched);

internal sealed partial class FleetSimulator(
    IHttpClientFactory clients, IOptions<SimulatorOptions> options, TimeProvider clock, ILogger<FleetSimulator> logger) : BackgroundService
{
    public const string Client = "fleetly";
    private const int BatchSize = 400;
    private static readonly TimeSpan Watched = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Unwatched = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan Orders = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan Past = TimeSpan.FromHours(3);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var agencies = new Dictionary<string, Task>();
        while (!stoppingToken.IsCancellationRequested)
        {
            // An agency opened later gets its cars moving without a restart.
            foreach (var file in Directory.Exists(options.Value.KeysDirectory) ? Directory.GetFiles(options.Value.KeysDirectory) : [])
            {
                if (!agencies.ContainsKey(file))
                {
                    agencies[file] = Task.Run(() => FollowAsync(file, stoppingToken), stoppingToken);
                }
            }

            await Task.Delay(TimeSpan.FromSeconds(30), clock, stoppingToken);
        }
    }

    private async Task FollowAsync(string keyFile, CancellationToken ct)
    {
        var name = Path.GetFileName(keyFile);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await DriveAsync((await File.ReadAllTextAsync(keyFile, ct)).Trim(), ct);
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                // The API restarts or the key changed: wait, read the key again and go on.
                Interrupted(name, exception.Message);
                await Task.Delay(TimeSpan.FromSeconds(5), clock, ct);
            }
        }
    }

    private async Task DriveAsync(string key, CancellationToken ct)
    {
        using var http = clients.CreateClient(Client);
        http.BaseAddress = options.Value.Api;
        http.DefaultRequestHeaders.Add("X-Device-Key", key);
        var orders = await OrdersAsync(http, ct);
        var journeys = new Journeys(orders.City);
        var askedAt = clock.GetUtcNow();
        var parked = new HashSet<Guid>();
        await FillPastAsync(http, orders, journeys, ct);
        var watched = orders.Watched;
        while (true)
        {
            var now = clock.GetUtcNow();
            if (now - askedAt >= Orders)
            {
                (orders, askedAt) = (await OrdersAsync(http, ct), now);
            }

            var batch = new List<Position>();
            foreach (var vehicle in orders.Vehicles)
            {
                if (vehicle.OnTheRoad)
                {
                    parked.Remove(vehicle.Id);
                    batch.Add(ToPosition(vehicle.Id, now, journeys.For(vehicle.Id).At(now)));
                }
                else if (parked.Add(vehicle.Id))
                {
                    journeys.Forget(vehicle.Id);
                    var depot = Journeys.Depot(orders.City);
                    // Side by side in the car park, not one on top of the other.
                    var place = parked.Count;
                    batch.Add(new Position(vehicle.Id, now, depot[0] + (place % 6 * 0.00012), depot[1] - (place / 6 * 0.00016), 0, 0));
                }
            }

            foreach (var part in batch.Chunk(BatchSize))
            {
                watched = await SendAsync(http, part, ct);
            }

            await Task.Delay(watched || (batch.Count == 0 && orders.Watched) ? Watched : Unwatched, clock, ct);
        }
    }

    /// <summary>After a long stop, the last hours are filled in: the map opens with a trail, not with a lonely point.</summary>
    private async Task FillPastAsync(HttpClient http, TrackingOrders orders, Journeys journeys, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var missing = orders.Vehicles.Where(vehicle => vehicle.OnTheRoad)
            .SelectMany(vehicle =>
            {
                var journey = journeys.For(vehicle.Id);
                var from = vehicle.At is { } last && last > now - Past ? last : now - Past;
                return Enumerable.Range(1, Math.Max(0, (int)(now - from).TotalMinutes - 1)).Select(minute => from.AddMinutes(minute))
                    .Select(at => ToPosition(vehicle.Id, at, journey.At(at)));
            }).ToList();
        foreach (var part in missing.Chunk(BatchSize))
        {
            await SendAsync(http, part, ct);
        }
    }

    private static Position ToPosition(Guid vehicle, DateTimeOffset at, Fix fix) =>
        new(vehicle, at, Math.Round(fix.Place.Longitude, 6), Math.Round(fix.Place.Latitude, 6), fix.SpeedKmh, fix.Place.Heading);

    private static async Task<TrackingOrders> OrdersAsync(HttpClient http, CancellationToken ct) =>
        (await http.GetFromJsonAsync<TrackingOrders>("/api/tracking/orders", ct))!;

    private static async Task<bool> SendAsync(HttpClient http, IReadOnlyList<Position> positions, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync("/api/tracking/positions", new PositionBatch(positions), ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<BatchResult>(ct))!.Watched;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The GPS of {Agency} pauses: {Reason}")]
    private partial void Interrupted(string agency, string reason);
}
