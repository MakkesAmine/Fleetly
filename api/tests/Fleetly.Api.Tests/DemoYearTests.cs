using Fleetly.Api.Tests.Infrastructure;
using Fleetly.Domain.Contracts;
using Fleetly.Infrastructure.Documents;
using Fleetly.Infrastructure.Persistence;
using Fleetly.Migrator.Demo;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Tests;

/// <summary>Four weeks of the demo, then the books are checked: hundreds of rentals through the real services.</summary>
public sealed class DemoYearTests(DatabaseServer server)
{
    [Fact]
    public async Task The_books_of_the_demo_balance()
    {
        await using var database = await server.CreateAsync();
        await DemoYear.WriteAsync(database.Owner, database.AppConnection, "a-test-password", DateTimeOffset.UtcNow, TestContext.Current.CancellationToken, historyDays: 28);
        Task<long> CountAsync(string sql) => database.OwnerScalarAsync<long>(sql);

        Assert.True(await CountAsync("SELECT count(*) FROM fleetly.reservation WHERE status = 'Completed'") > 40);
        // No number is missing, none is used twice.
        Assert.Equal(0L, await CountAsync("""
            SELECT count(*) FROM (SELECT count(*) AS issued, max(split_part(number, '-', 3)::int) AS last
              FROM fleetly.invoice GROUP BY split_part(number, '-', 1), split_part(number, '-', 2)) books WHERE issued <> last
            """));
        // Every dinar received has its invoice, every dinar given back has its credit note.
        Assert.Equal(0L, await CountAsync("""
            SELECT count(*) FROM fleetly.reservation r JOIN fleetly.reservation_account a ON a.reservation_id = r.id
            WHERE a.due_millimes <> a.received_millimes
              AND ((r.status = 'Completed' AND r.ends_at < now() - interval '15 days') OR (r.status = 'Cancelled' AND r.cancelled_at < now() - interval '4 days'))
            """));
        // Nobody drove away before paying the rental, and no advance was forgotten.
        Assert.Equal(0L, await CountAsync("""
            SELECT count(*) FROM fleetly.reservation r JOIN fleetly.reservation_account a ON a.reservation_id = r.id
            WHERE (r.status = 'InProgress' AND a.received_millimes < r.total_millimes)
               OR (r.status = 'Confirmed' AND r.source = 'Storefront' AND a.received_millimes < r.advance_millimes)
            """));
        Assert.True(await CountAsync("SELECT count(DISTINCT method) FROM fleetly.payment") == 4);
        Assert.True(await CountAsync("SELECT count(*) FROM fleetly.payment WHERE direction = 'Out'") > 0);
        // A car never drove backwards, and a closed rental has nothing pending.
        Assert.Equal(0L, await CountAsync("""
            SELECT count(*) FROM (SELECT odometer_km < lag(odometer_km) OVER (PARTITION BY vehicle_id ORDER BY at) AS back FROM fleetly.handover) steps WHERE back
            """));
        Assert.Equal(0L, await CountAsync("""
            SELECT count(*) FROM fleetly.reservation r JOIN fleetly.rental_contract c ON c.reservation_id = r.id JOIN fleetly.deposit d ON d.reservation_id = r.id
            WHERE r.status = 'Completed' AND (c.status <> 'Closed' OR d.status = 'Held')
            """));

        // What is stored is still exactly what was signed.
        var options = new DbContextOptionsBuilder<FleetlyDb>().UseNpgsql(database.Owner).Options;
        await using var db = new FleetlyDb(options);
        await using var _ = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        db.AgencyId = await db.Agencies.Select(row => row.Id).SingleAsync(TestContext.Current.CancellationToken);
        var contracts = await db.Set<RentalContract>().Where(row => row.Content != null).Take(50).ToListAsync(TestContext.Current.CancellationToken);
        Assert.NotEmpty(contracts);
        Assert.All(contracts, contract => Assert.Equal(contract.ContentSha256, Fingerprint.Of(contract.Content)));
    }
}
