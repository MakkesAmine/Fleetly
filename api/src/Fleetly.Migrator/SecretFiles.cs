using System.Security.Cryptography;
using Fleetly.Api.Modules.Accounts;
using Npgsql;

namespace Fleetly.Migrator;

/// <summary>
/// Secrets that nobody has to choose or to see: created once, in a volume shared by the containers.
/// </summary>
internal sealed class SecretFiles(string directory)
{
    private const string DeviceName = "Simulator";

    /// <summary>One key per demonstration agency, for the GPS simulator. The database keeps its fingerprint only: a lost file means a new key.</summary>
    public async Task EnsureDeviceKeysAsync(NpgsqlDataSource owner, CancellationToken cancellationToken)
    {
        var folder = Directory.CreateDirectory(Path.Combine(directory, "gps")).FullName;
        await using var connection = await owner.OpenConnectionAsync(cancellationToken);
        var agencies = new List<(Guid Id, string Slug)>();
        await using (var read = new NpgsqlCommand("SELECT id, slug FROM fleetly.agency WHERE demo", connection))
        await using (var rows = await read.ExecuteReaderAsync(cancellationToken))
        {
            while (await rows.ReadAsync(cancellationToken))
            {
                agencies.Add((rows.GetGuid(0), rows.GetString(1)));
            }
        }

        foreach (var (id, slug) in agencies)
        {
            var file = Path.Combine(folder, slug);
            var known = File.Exists(file) ? (await File.ReadAllTextAsync(file, cancellationToken)).Split('.') : [];
            if (known.Length == 2 && await ExecuteAsync(connection, """
                    UPDATE fleetly.device_key SET name = name WHERE agency_id = $1 AND name = $2 AND key_hash = $3 AND revoked_at IS NULL
                    """, id, AccountEndpoints.Hash(known[1]), cancellationToken) == 1)
            {
                continue;
            }

            var secret = RandomNumberGenerator.GetHexString(64, lowercase: true);
            await ExecuteAsync(connection, """
                WITH old AS (UPDATE fleetly.device_key SET revoked_at = now() WHERE agency_id = $1 AND name = $2 AND revoked_at IS NULL)
                INSERT INTO fleetly.device_key (agency_id, name, key_hash) VALUES ($1, $2, $3)
                """, id, AccountEndpoints.Hash(secret), cancellationToken);
            Write(file, $"{id:N}.{secret}");
        }
    }

    private static async Task<int> ExecuteAsync(NpgsqlConnection connection, string sql, Guid agency, string hash, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection)
        {
            Parameters = { new() { Value = agency }, new() { Value = DeviceName }, new() { Value = hash } },
        };
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void Write(string file, string content)
    {
        File.WriteAllText(file, content);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }
}
