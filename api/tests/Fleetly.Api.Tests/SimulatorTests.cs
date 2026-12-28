using Fleetly.GpsSimulator;

namespace Fleetly.Api.Tests;

public sealed class SimulatorTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 14, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("a1", 118, 9)]
    [InlineData("city", 48, 14)]
    [InlineData("tataouine", 78, 8)]
    public void The_speed_shown_is_the_speed_driven(string road, double cruise, double wave)
    {
        var journey = new Journey(Road.All[road], cruise, wave, TimeSpan.FromMinutes(10), TimeSpan.Zero);

        for (var second = 0; second < 6 * 3600; second += 30)
        {
            var (from, to) = (journey.At(Start.AddSeconds(second)), journey.At(Start.AddSeconds(second + 1)));
            var driven = Road.Distance([from.Place.Longitude, from.Place.Latitude], [to.Place.Longitude, to.Place.Latitude]) * 3600;
            // A corner is a little shorter than the road, and one second may contain a stop.
            Assert.InRange(driven, 0, from.SpeedKmh + 6);
            Assert.InRange(from.Place.Heading, 0, 359);
        }
    }

    [Fact]
    public void Every_road_is_long_enough_and_stays_in_the_country()
    {
        Assert.Equal(11, Road.All.Count);
        Assert.All(Road.All.Values, road =>
        {
            Assert.InRange(road.Length, 50, 200);
            for (var km = 0.0; km < road.Length; km += 5)
            {
                var place = road.At(km, back: false);
                Assert.InRange(place.Longitude, 8.3, 11.2);
                Assert.InRange(place.Latitude, 32.5, 37.5);
            }
        });
    }

    [Fact]
    public void A_restart_does_not_move_the_cars()
    {
        var car = Guid.CreateVersion7();

        Assert.Equal(new Journeys("Tunis").For(car).At(Start), new Journeys("Tunis").For(car).At(Start));
    }
}
