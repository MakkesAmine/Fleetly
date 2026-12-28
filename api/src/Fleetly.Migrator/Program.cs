using Fleetly.Infrastructure.Persistence;
using Fleetly.Migrator.Demo;
using Npgsql;

namespace Fleetly.Migrator;

/// <summary>Runs with the owner of the database, then stops. The API never knows this password.</summary>
internal static class MigratorProgram
{
    /// <summary>Prepares the database, and writes one demo year if DEMO_PASSWORD is set.</summary>
    private static async Task Main()
    {
        var cancellation = CancellationToken.None;
        await using var owner = NpgsqlDataSource.Create(Required("ConnectionStrings__Owner"));
        var secrets = new SecretFiles(Environment.GetEnvironmentVariable("SECRETS_DIR") ?? "/run/fleetly");

        var applied = await MigrationRunner.ApplyAsync(owner, cancellation);
        Console.WriteLine(applied.Count == 0 ? "The schema is up to date." : $"Applied: {string.Join(", ", applied)}");

        if (Environment.GetEnvironmentVariable("DEMO_PASSWORD") is { Length: > 0 } password && !await DemoYear.ExistsAsync(owner, cancellation))
        {
            Console.WriteLine("Writing one year of synthetic data for three fictional agencies: one or two minutes.");
            Console.WriteLine(await DemoYear.WriteAsync(owner, Required("ConnectionStrings__Fleetly"), password, DateTimeOffset.UtcNow, cancellation));
        }

        await secrets.EnsureDeviceKeysAsync(owner, cancellation);
    }

    private static string Required(string name) => Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException($"Set the {name} environment variable.");
}
