using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fleetly.GpsSimulator;

/// <summary>Plays the part of the GPS boxes: no real vehicle is tracked. It only knows the key of each agency.</summary>
internal static class SimulatorProgram
{
    private static async Task Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning); // a batch every few seconds
        builder.Services.Configure<SimulatorOptions>(builder.Configuration.GetSection("Gps"));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddHttpClient(FleetSimulator.Client, client => client.Timeout = TimeSpan.FromSeconds(10));
        builder.Services.AddHostedService<FleetSimulator>();
        await builder.Build().RunAsync();
    }
}
