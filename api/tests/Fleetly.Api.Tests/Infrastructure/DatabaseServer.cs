using Fleetly.Api.Tests.Infrastructure;
using Fleetly.Infrastructure.Persistence;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(DatabaseServer))]

namespace Fleetly.Api.Tests.Infrastructure;

/// <summary>One real PostgreSQL for the whole run. Each test class works in its own copy of the migrated database.</summary>
public sealed class DatabaseServer : IAsyncLifetime
{
    private static readonly string AppPassword = Guid.NewGuid().ToString("N");
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgis/postgis:18-3.7")
        // Data that only lives for the tests: no need to wait for the disk.
        .WithCommand("-c", "fsync=off", "-c", "synchronous_commit=off", "-c", "full_page_writes=off", "-c", "max_connections=300")
        .Build();
    private readonly SemaphoreSlim _copying = new(1);
    private int _copies;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        await ExecuteAsync("postgres", $"""
            CREATE ROLE fleetly_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS PASSWORD '{AppPassword}';
            """);
        await ExecuteAsync("postgres", "CREATE DATABASE fleetly_template");
        await using var owner = NpgsqlDataSource.Create(ConnectionString("fleetly_template", pooling: false));
        await MigrationRunner.ApplyAsync(owner);
    }

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    public async Task<TestDatabase> CreateAsync()
    {
        var name = $"test_{Interlocked.Increment(ref _copies)}";
        await _copying.WaitAsync();
        try
        {
            await ExecuteAsync("postgres", $"CREATE DATABASE {name} TEMPLATE fleetly_template");
        }
        finally
        {
            _copying.Release();
        }

        var app = new NpgsqlConnectionStringBuilder(ConnectionString(name)) { Username = "fleetly_app", Password = AppPassword };
        return new TestDatabase(ConnectionString(name), app.ConnectionString);
    }

    private string ConnectionString(string database, bool pooling = true) =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = database, Pooling = pooling, MaxPoolSize = 60 }.ConnectionString;

    private async Task ExecuteAsync(string database, string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString(database, pooling: false));
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

public sealed class TestDatabase(string ownerConnection, string appConnection) : IAsyncDisposable
{
    public string OwnerConnection { get; } = ownerConnection;
    public string AppConnection { get; } = appConnection;

    /// <summary>The owner sees everything: used to prepare rows and to check what was really written.</summary>
    public NpgsqlDataSource Owner { get; } = NpgsqlDataSource.Create(ownerConnection);

    /// <summary>The role of the application, without the application.</summary>
    public NpgsqlDataSource App { get; } = NpgsqlDataSource.Create(appConnection);

    public async Task<T> OwnerScalarAsync<T>(string sql, params object[] values)
    {
        await using var command = Owner.CreateCommand(sql);
        foreach (var value in values)
        {
            command.Parameters.Add(new() { Value = value });
        }

        return (T)(await command.ExecuteScalarAsync())!;
    }

    public async Task OwnerAsync(string sql, params object[] values)
    {
        await using var command = Owner.CreateCommand(sql);
        foreach (var value in values)
        {
            command.Parameters.Add(new() { Value = value });
        }

        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Runs SQL as the application would, with a context set by hand.</summary>
    public async Task<object?> AsAppAsync(Guid? agency, string role, string sql, Guid? customer = null, Guid? user = null)
    {
        await using var connection = await App.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var context = new NpgsqlCommand("""
            SELECT set_config('app.agency_id', $1, true), set_config('app.role', $2, true),
                   set_config('app.customer_id', $3, true), set_config('app.user_id', $4, true)
            """, connection))
        {
            context.Parameters.Add(new() { Value = agency?.ToString() ?? "" });
            context.Parameters.Add(new() { Value = role });
            context.Parameters.Add(new() { Value = customer?.ToString() ?? "" });
            context.Parameters.Add(new() { Value = user?.ToString() ?? "" });
            await context.ExecuteNonQueryAsync();
        }

        await using var command = new NpgsqlCommand(sql, connection);
        var result = await command.ExecuteScalarAsync();
        await transaction.CommitAsync();
        return result;
    }

    public async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await Owner.DisposeAsync();
    }
}

public abstract class DatabaseTest(DatabaseServer server) : IAsyncLifetime
{
    protected TestDatabase Database { get; private set; } = null!;

    public virtual async ValueTask InitializeAsync() => Database = await server.CreateAsync();

    public virtual async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        await Database.DisposeAsync();
    }
}
