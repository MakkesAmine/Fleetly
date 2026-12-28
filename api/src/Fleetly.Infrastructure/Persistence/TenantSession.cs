using System.Data.Common;
using Fleetly.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Fleetly.Infrastructure.Persistence;

/// <summary>
/// The only door to the data of an agency. It opens one transaction and tells PostgreSQL who is asking; row-level
/// security does the rest. Without it, every business table looks empty.
/// </summary>
public sealed class TenantSession(FleetlyDb db)
{
    private readonly List<Func<CancellationToken, Task>> _afterCommit = [];
    private IDbContextTransaction? _transaction;

    public Guid AgencyId { get; private set; }
    public Guid? UserId { get; private set; }
    public Guid? CustomerId { get; private set; }
    public MemberRole? MemberRole { get; private set; }
    public bool IsOpen => _transaction is not null;

    /// <summary>A visitor of the storefront: vehicles, prices and occupied periods, nothing personal.</summary>
    public Task OpenPublicAsync(Guid agencyId, CancellationToken cancellationToken) =>
        OpenAsync(agencyId, null, "public", [], cancellationToken);

    /// <summary>A signed-in customer: read-only, and only their own rows.</summary>
    public async Task OpenCustomerAsync(Guid agencyId, Guid userId, CancellationToken cancellationToken)
    {
        var found = await OpenAsync(agencyId, userId, "customer",
            [
                """
                SELECT set_config('app.customer_id', coalesce(
                  (SELECT id::text FROM fleetly.customer WHERE agency_id = $1 AND user_id = $2), ''), true)
                """,
            ], cancellationToken);
        CustomerId = found is { Length: > 0 } ? Guid.Parse(found) : null;
    }

    /// <summary>A member of the agency. Membership is read on every request, so a removal works at once.</summary>
    public async Task<bool> OpenStaffAsync(Guid agencyId, Guid userId, CancellationToken cancellationToken)
    {
        var role = await OpenAsync(agencyId, userId, "public",
            [
                """
                WITH member AS (SELECT role FROM fleetly.agency_member WHERE agency_id = $1 AND user_id = $2)
                SELECT role, set_config('app.role', 'staff', true) FROM member
                """,
            ], cancellationToken);
        if (role is null)
        {
            return false;
        }

        MemberRole = Enum.Parse<MemberRole>(role);
        return true;
    }

    /// <summary>An agency that does not exist yet, opened by this account, which still sees its own memberships.</summary>
    public Task OpenNewAgencyAsync(Guid agencyId, Guid userId, CancellationToken cancellationToken) =>
        OpenAsync(agencyId, userId, "system", [], cancellationToken);

    /// <summary>Scheduled tasks and GPS batches, for one agency at a time.</summary>
    public Task OpenSystemAsync(Guid agencyId, CancellationToken cancellationToken) =>
        OpenAsync(agencyId, null, "system", [], cancellationToken);

    /// <summary>The outbox of every agency, and nothing else.</summary>
    public Task OpenSenderAsync(CancellationToken cancellationToken) => OpenAsync(Guid.Empty, null, "sender", [], cancellationToken);

    /// <summary>The state of a message is written in the agency and in the outbox together.</summary>
    public async Task ActAsSenderAsync(CancellationToken cancellationToken)
    {
        EnsureOpen();
        await db.Database.ExecuteSqlRawAsync("SELECT set_config('app.role', 'sender', true)", cancellationToken);
    }

    /// <summary>An account before any agency is chosen: only its own memberships and customer records.</summary>
    public Task OpenAccountAsync(Guid userId, CancellationToken cancellationToken) =>
        OpenAsync(Guid.Empty, userId, "customer", [], cancellationToken);

    /// <summary>
    /// Customers cannot write. Once their request is checked, the code carries it out with the rights of the agency.
    /// Call it as late as possible: from here on, only the code protects one customer from another.
    /// </summary>
    public async Task ActForAgencyAsync(CancellationToken cancellationToken)
    {
        EnsureOpen();
        await db.Database.ExecuteSqlRawAsync("SELECT set_config('app.role', 'system', true)", cancellationToken);
    }

    public async Task AllowOdometerCorrectionAsync(CancellationToken cancellationToken)
    {
        EnsureOpen();
        await db.Database.ExecuteSqlRawAsync("SELECT set_config('app.odometer_correction', 'yes', true)", cancellationToken);
    }

    /// <summary>For what must not happen if the transaction fails: live messages, for example.</summary>
    public void AfterCommit(Func<CancellationToken, Task> action) => _afterCommit.Add(action);

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        EnsureOpen();
        cancellationToken.ThrowIfCancellationRequested();
        // From here on it goes to the end, even if the visitor closes the page: the others must hear what was saved.
        await _transaction!.CommitAsync(CancellationToken.None);
        await CloseAsync();
        foreach (var action in _afterCommit)
        {
            await action(CancellationToken.None);
        }

        _afterCommit.Clear();
    }

    public async Task RollbackAsync()
    {
        if (_transaction is not null)
        {
            await _transaction.RollbackAsync(CancellationToken.None);
            await CloseAsync();
        }

        _afterCommit.Clear();
        db.ChangeTracker.Clear();
    }

    private async Task<string?> OpenAsync(
        Guid agencyId, Guid? userId, string role, IReadOnlyList<string> next, CancellationToken cancellationToken)
    {
        if (_transaction is not null)
        {
            throw new InvalidOperationException("A session is already open.");
        }

        _transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        (AgencyId, UserId, CustomerId, MemberRole, db.AgencyId) = (agencyId, userId, null, null, agencyId);

        // One round trip: the context and what depends on it travel in the same batch.
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await using var batch = new NpgsqlBatch(connection, (NpgsqlTransaction)_transaction.GetDbTransaction());
        batch.BatchCommands.Add(new NpgsqlBatchCommand("""
            SELECT set_config('app.agency_id', $1, true), set_config('app.user_id', $2, true),
                   set_config('app.role', $3, true), set_config('app.customer_id', '', true)
            """)
        {
            Parameters =
            {
                new() { Value = agencyId == Guid.Empty ? "" : agencyId.ToString() },
                new() { Value = userId?.ToString() ?? "" },
                new() { Value = role },
            },
        });
        foreach (var sql in next)
        {
            batch.BatchCommands.Add(new NpgsqlBatchCommand(sql)
            {
                Parameters = { new() { Value = agencyId }, new() { Value = userId!.Value } },
            });
        }

        await using DbDataReader reader = await batch.ExecuteReaderAsync(cancellationToken);
        string? last = null;
        do
        {
            last = await reader.ReadAsync(cancellationToken) && !await reader.IsDBNullAsync(0, cancellationToken)
                ? reader.GetString(0)
                : null;
        }
        while (await reader.NextResultAsync(cancellationToken));

        return last;
    }

    private async Task CloseAsync()
    {
        await _transaction!.DisposeAsync();
        _transaction = null;
    }

    private void EnsureOpen()
    {
        if (_transaction is null)
        {
            throw new InvalidOperationException("Open the session first.");
        }
    }
}
