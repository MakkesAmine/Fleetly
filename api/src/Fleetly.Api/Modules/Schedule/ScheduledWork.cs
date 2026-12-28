using System.Globalization;
using Fleetly.Api.Modules.Rental;
using Fleetly.Api.Modules.Tracking;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Fleet;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Schedule;

/// <summary>
/// What must happen without anyone asking. Each task can run twice, on two servers, or after a restart, without a
/// second effect: the state is in the business tables and the unique indexes refuse a duplicate.
/// </summary>
internal sealed class ScheduledWork(FleetlyDb db, TenantSession session, ReservationService reservations, LiveUpdates live, TimeProvider clock)
{
    /// <summary>The number of days left that raises a reminder.</summary>
    private static readonly int[] Steps = [1, 7, 30];

    public async Task ExpireUnpaidAsync(CancellationToken ct)
    {
        foreach (var agency in await db.Agencies.ToListAsync(ct))
        {
            await session.OpenSystemAsync(agency.Id, ct);
            await reservations.ExpireUnpaidAsync(null, ct);
            await session.CommitAsync(ct);
        }
    }

    public async Task RemindAsync(CancellationToken ct)
    {
        foreach (var agency in await db.Agencies.ToListAsync(ct))
        {
            await session.OpenSystemAsync(agency.Id, ct);
            if (await RemindAsync(agency, ct) > 0)
            {
                live.AlertsChangedAfterCommit(session);
            }

            await session.CommitAsync(ct);
            db.ChangeTracker.Clear();
        }
    }

    private async Task<int> RemindAsync(Agency agency, CancellationToken ct)
    {
        var today = agency.LocalDay(clock.GetUtcNow());
        var vehicles = await db.Vehicles.Where(row => row.Status == VehicleStatus.Active).ToDictionaryAsync(row => row.Id, ct);
        var limit = today.AddDays(30);
        var raised = 0;
        foreach (var paper in await db.VehicleDocuments.Where(row => row.SupersededAt == null && row.ExpiresOn <= limit).ToListAsync(ct))
        {
            if (vehicles.ContainsKey(paper.VehicleId))
            {
                raised += await RaiseDeadlineAsync(agency.Id, paper.VehicleId, AlertKind.DocumentExpiry, paper.Kind.ToString(), paper.ExpiresOn, today, ct);
            }
        }

        foreach (var vehicle in vehicles.Values.Where(row => row.OperationEndsOn <= limit))
        {
            raised += await RaiseDeadlineAsync(agency.Id, vehicle.Id, AlertKind.EndOfOperation, "Operation", vehicle.OperationEndsOn, today, ct);
        }

        foreach (var plan in await db.MaintenancePlans.ToListAsync(ct))
        {
            if (vehicles.TryGetValue(plan.VehicleId, out var vehicle)
                && MaintenanceRules.Due(plan, vehicle.OdometerKm, today) is { Level: not DueLevel.Fine } due)
            {
                // One reminder when it is near, one when it is late, then silence until the work is done.
                raised += await RaiseAsync(agency.Id, plan.VehicleId, AlertKind.MaintenanceDue, $"{plan.Task}|{plan.LastDoneOn:yyyy-MM-dd}|", due.Level.ToString(),
                    new { task = plan.Task.ToString(), level = due.Level.ToString() }, ct);
            }
        }

        return raised;
    }

    private Task<int> RaiseDeadlineAsync(Guid agencyId, Guid vehicleId, AlertKind kind, string what, DateOnly on, DateOnly today, CancellationToken ct)
    {
        var left = on.DayNumber - today.DayNumber;
        var step = Array.Find(Steps, days => left <= days); // the closest step only: a paper seen late does not raise three reminders
        return RaiseAsync(agencyId, vehicleId, kind, $"{what}|{on:yyyy-MM-dd}|", step.ToString(CultureInfo.InvariantCulture),
            new { what, on = on.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), step = step.ToString(CultureInfo.InvariantCulture) }, ct);
    }

    private async Task<int> RaiseAsync(Guid agencyId, Guid vehicleId, AlertKind kind, string subject, string step, object details, CancellationToken ct)
    {
        var (now, name, full, json) = (clock.GetUtcNow().UtcDateTime, kind.ToString(), subject + step, System.Text.Json.JsonSerializer.Serialize(details));
        var raised = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO fleetly.alert (agency_id, vehicle_id, kind, subject, details, opened_at)
            VALUES ({agencyId}, {vehicleId}, {name}, {full}, {json}::jsonb, {now}) ON CONFLICT DO NOTHING
            """, ct);
        if (raised > 0)
        {
            // The new reminder replaces the previous one about the same thing.
            await db.Alerts.Where(row => row.VehicleId == vehicleId && row.Kind == kind && row.ClosedAt == null && row.Subject.StartsWith(subject) && row.Subject != full)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.ClosedAt, clock.GetUtcNow()), ct);
        }

        return raised;
    }

    /// <summary>New partitions for the coming days, and no position older than what each agency announced to its customers.</summary>
    public async Task CleanPositionsAsync(CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync("SELECT fleetly.maintain_position_partitions()", ct);
        foreach (var agency in await db.Agencies.ToListAsync(ct))
        {
            var limit = clock.GetUtcNow().AddDays(-agency.PositionRetentionDays).UtcDateTime;
            await session.OpenSystemAsync(agency.Id, ct);
            await db.Database.ExecuteSqlAsync($"DELETE FROM fleetly.vehicle_position WHERE agency_id = {agency.Id} AND recorded_at < {limit}", ct);
            await session.CommitAsync(ct);
        }
    }
}
