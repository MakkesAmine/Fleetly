namespace Fleetly.GpsSimulator;

internal readonly record struct Fix(Place Place, int SpeedKmh);

/// <summary>
/// A car going back and forth on a road, with a stop at each end. The position depends on the time only: after a
/// restart every car is where it should be, and the past can be filled in.
/// </summary>
internal sealed record Journey(Road Road, double CruiseKmh, double WaveKmh, TimeSpan Stop, TimeSpan Offset)
{
    private const double WaveSeconds = 95;

    public Fix At(DateTimeOffset time)
    {
        var oneWay = Road.Length / CruiseKmh * 3600;
        var cycle = 2 * (oneWay + Stop.TotalSeconds);
        var second = (time.ToUnixTimeMilliseconds() / 1000d + Offset.TotalSeconds) % cycle;
        var back = second >= cycle / 2;
        second -= back ? cycle / 2 : 0;
        if (second >= oneWay)
        {
            return new Fix(Road.At(back ? 0 : Road.Length, back), 0);
        }

        // Speed = cruise + wave x sin(...), and the distance is its exact integral: the two always agree.
        var angle = 2 * Math.PI * second / WaveSeconds;
        var km = (CruiseKmh * second / 3600) + (WaveKmh / 3600 * WaveSeconds / (2 * Math.PI) * (1 - Math.Cos(angle)));
        var speed = CruiseKmh + (WaveKmh * Math.Sin(angle));
        return new Fix(Road.At(back ? Road.Length - km : km, back), Math.Max(0, (int)Math.Round(speed)));
    }
}

/// <summary>Which road for which car. The first cars show what the rules of the agency are for.</summary>
internal sealed class Journeys(string city)
{
    private static readonly Dictionary<string, (string Road, double Cruise, double Wave)[]> ByCity = new()
    {
        ["Djerba"] = [("djerba", 62, 9), ("tataouine", 78, 8)],
        ["Sousse"] = [("kairouan", 76, 8), ("a1", 106, 7), ("south", 104, 6)],
        [""] =
        [
            ("a1", 118, 9), // too fast now and then
            ("west", 74, 8), // crosses the limit of the authorized area at the end
            ("cap", 70, 9), ("a4", 101, 7), ("city", 48, 14), ("north", 68, 9), ("a3", 98, 7), ("a1", 104, 6), ("kairouan", 76, 8), ("south", 106, 6),
        ],
    };

    private readonly Dictionary<Guid, Journey> _known = [];
    private readonly (string Road, double Cruise, double Wave)[] _roads = ByCity.GetValueOrDefault(city) ?? ByCity[""];

    public static double[] Depot(string city) => city switch
    {
        "Djerba" => [10.8573, 33.8769],
        "Sousse" => [10.6203, 35.8347],
        _ => [10.1829, 36.7952],
    };

    public Journey For(Guid vehicle)
    {
        if (!_known.TryGetValue(vehicle, out var journey))
        {
            var (road, cruise, wave) = _roads[_known.Count % _roads.Length];
            var seed = vehicle.ToByteArray()[^1];
            _known[vehicle] = journey = new Journey(Road.All[road], cruise, wave, TimeSpan.FromMinutes(6 + (seed % 12)), TimeSpan.FromMinutes(seed * 7));
        }

        return journey;
    }

    public void Forget(Guid vehicle) => _known.Remove(vehicle);
}
