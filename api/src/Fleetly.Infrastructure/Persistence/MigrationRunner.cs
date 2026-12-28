using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace Fleetly.Infrastructure.Persistence;

/// <summary>
/// Applies the numbered SQL files, each in its own transaction and only once. A file already applied can no longer
/// change: the runner compares its fingerprint and stops.
/// </summary>
public static class MigrationRunner
{
    private const long LockKey = 7_302_026;

    public static async Task<IReadOnlyList<string>> ApplyAsync(NpgsqlDataSource owner, CancellationToken cancellationToken = default)
    {
        await using var connection = await owner.OpenConnectionAsync(cancellationToken);
        await ExecuteAsync(connection, $"SELECT pg_advisory_lock({LockKey})", cancellationToken);
        await ExecuteAsync(connection, """
            CREATE SCHEMA IF NOT EXISTS fleetly;
            CREATE TABLE IF NOT EXISTS fleetly.schema_migration (
              name text PRIMARY KEY, sha256 text NOT NULL, applied_at timestamptz NOT NULL DEFAULT now());
            """, cancellationToken);

        var applied = new Dictionary<string, string>();
        await using (var command = new NpgsqlCommand("SELECT name, sha256 FROM fleetly.schema_migration", connection))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                applied.Add(reader.GetString(0), reader.GetString(1));
            }
        }

        var done = new List<string>();
        foreach (var (name, sql) in ReadAll())
        {
            var sha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sql)));
            if (applied.TryGetValue(name, out var known))
            {
                if (known != sha256)
                {
                    throw new InvalidOperationException($"{name} was changed after it was applied: write a new migration instead.");
                }

                continue;
            }

            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await ExecuteAsync(connection, sql, cancellationToken);
            await using var record = new NpgsqlCommand(
                "INSERT INTO fleetly.schema_migration (name, sha256) VALUES ($1, $2)", connection, transaction)
            {
                Parameters = { new() { Value = name }, new() { Value = sha256 } },
            };
            await record.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            done.Add(name);
        }

        await ExecuteAsync(connection, $"SELECT pg_advisory_unlock({LockKey})", cancellationToken);
        return done;
    }

    private static IEnumerable<(string Name, string Sql)> ReadAll()
    {
        var assembly = typeof(MigrationRunner).Assembly;
        foreach (var name in assembly.GetManifestResourceNames()
                     .Where(name => name.EndsWith(".sql", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!, Encoding.UTF8);
            // Same fingerprint whatever the line endings of the checkout
            yield return (name, reader.ReadToEnd().ReplaceLineEndings("\n"));
        }
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
