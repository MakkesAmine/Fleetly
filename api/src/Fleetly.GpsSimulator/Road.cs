using System.Text.Json;

namespace Fleetly.GpsSimulator;

internal readonly record struct Place(double Longitude, double Latitude, int Heading);

/// <summary>A real road of Tunisia, as a line of points with the distance from the start. Shapes © OpenStreetMap contributors.</summary>
internal sealed class Road
{
    private const double KmPerDegree = 111.195;
    private readonly double[][] _points;
    private readonly double[] _km;

    private Road(string name, double[][] points)
    {
        (Name, _points, _km) = (name, points, new double[points.Length]);
        for (var i = 1; i < points.Length; i++)
        {
            _km[i] = _km[i - 1] + Distance(points[i - 1], points[i]);
        }
    }

    public string Name { get; }
    public double Length => _km[^1];

    public static IReadOnlyDictionary<string, Road> All { get; } = Load();

    /// <summary>Where a car is after some kilometres, and which way it looks.</summary>
    public Place At(double km, bool back)
    {
        km = Math.Clamp(km, 0, Length);
        var index = Array.BinarySearch(_km, km);
        var next = Math.Clamp(index >= 0 ? index + 1 : ~index, 1, _km.Length - 1);
        var (from, to) = (_points[next - 1], _points[next]);
        var part = (km - _km[next - 1]) / Math.Max(_km[next] - _km[next - 1], 1e-9);
        var east = (to[0] - from[0]) * Math.Cos(from[1] * Math.PI / 180);
        var heading = (int)Math.Round(Math.Atan2(east, to[1] - from[1]) * 180 / Math.PI) + (back ? 180 : 0);
        return new Place(from[0] + ((to[0] - from[0]) * part), from[1] + ((to[1] - from[1]) * part), ((heading % 360) + 360) % 360);
    }

    public static double Distance(double[] a, double[] b)
    {
        var x = (b[0] - a[0]) * Math.Cos((a[1] + b[1]) / 2 * Math.PI / 180);
        return Math.Sqrt((x * x) + ((b[1] - a[1]) * (b[1] - a[1]))) * KmPerDegree;
    }

    private static Dictionary<string, Road> Load()
    {
        using var stream = typeof(Road).Assembly.GetManifestResourceStream("routes.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, double[][]>>(stream)!.ToDictionary(row => row.Key, row => new Road(row.Key, row.Value));
    }
}
