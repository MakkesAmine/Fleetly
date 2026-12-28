using System.ComponentModel.DataAnnotations;
using Fleetly.Api.Modules.Accounts;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;

namespace Fleetly.Api.Modules.Tracking;

public sealed record PositionInput(
    Guid VehicleId, DateTimeOffset At, [Range(-180, 180)] double Longitude, [Range(-90, 90)] double Latitude,
    [Range(0, 300)] int SpeedKmh, [Range(0, 359)] int Heading);

public sealed record PositionBatch([Required, MinLength(1), MaxLength(500)] IReadOnlyList<PositionInput> Positions);

/// <summary>Watched: someone looks at the map right now. The devices may send less often otherwise.</summary>
public sealed record BatchResult(int Saved, bool Watched);

public sealed record TrackedVehicle(Guid Id, bool OnTheRoad, double? Longitude, double? Latitude, DateTimeOffset? At);

public sealed record TrackingOrders(string City, bool Watched, IReadOnlyList<TrackedVehicle> Vehicles);

/// <summary>Receives the positions of the cars. Here they come from a simulator, with the key of its agency.</summary>
internal sealed class TrackingService(FleetlyDb db, TenantSession session, LiveUpdates live, IMemoryCache cache, TimeProvider clock)
{
    private const int StoppedBelowKmh = 3;

    /// <summary>"agency.secret": opens the session of the agency if the key is valid.</summary>
    public async Task OpenAsync(string? key, CancellationToken ct)
    {
        if (key?.Split('.') is not [{ } agency, { Length: >= 32 and <= 128 } secret] || !Guid.TryParseExact(agency, "N", out var agencyId))
        {
            throw Refused();
        }

        await session.OpenSystemAsync(agencyId, ct);
        var hash = AccountEndpoints.Hash(secret);
        var cacheKey = $"device:{agencyId}:{hash}";
        if (!cache.TryGetValue(cacheKey, out _))
        {
            if (!await db.DeviceKeys.AnyAsync(row => row.KeyHash == hash && row.RevokedAt == null, ct))
            {
                throw Refused();
            }

            cache.Set(cacheKey, true, TimeSpan.FromSeconds(30));
        }
    }

    public async Task<TrackingOrders> OrdersAsync(CancellationToken ct)
    {
        var agencyId = session.AgencyId;
        var vehicles = await db.Database.SqlQuery<TrackedVehicle>($"""
            SELECT v.id AS "Id", EXISTS (SELECT 1 FROM fleetly.reservation r WHERE r.agency_id = v.agency_id AND r.vehicle_id = v.id AND r.status = 'InProgress') AS "OnTheRoad",
              public.ST_X(p.location::public.geometry) AS "Longitude", public.ST_Y(p.location::public.geometry) AS "Latitude", p.recorded_at AS "At"
            FROM fleetly.vehicle v LEFT JOIN fleetly.vehicle_last_position p ON p.agency_id = v.agency_id AND p.vehicle_id = v.id
            WHERE v.agency_id = {agencyId} AND v.status = 'Active' ORDER BY v.id
            """).ToListAsync(ct);
        var city = await db.Agencies.Where(row => row.Id == agencyId).Select(row => row.City).SingleAsync(ct);
        await session.CommitAsync(ct);
        return new TrackingOrders(city, live.IsWatched(agencyId), vehicles);
    }

    private sealed record Saved(Guid VehicleId, double Longitude, double Latitude, int SpeedKmh, int Heading, DateTimeOffset At);

    public async Task<BatchResult> SaveAsync(PositionBatch batch, CancellationToken ct)
    {
        var agencyId = session.AgencyId;
        var now = clock.GetUtcNow();
        // Out of the kept days or in the future: the clock of the device is wrong.
        var positions = batch.Positions.Where(row => row.At > now.AddHours(-24) && row.At < now.AddMinutes(2)).ToList();
        var ids = positions.Select(row => row.VehicleId).ToArray();
        var times = positions.Select(row => row.At.UtcDateTime).ToArray();
        var longitudes = positions.Select(row => row.Longitude).ToArray();
        var latitudes = positions.Select(row => row.Latitude).ToArray();
        var speeds = positions.Select(row => row.SpeedKmh).ToArray();
        var headings = positions.Select(row => row.Heading).ToArray();

        // Sent twice, counted once; an old position never replaces a more recent one.
        var saved = await db.Database.SqlQuery<Saved>($"""
            WITH incoming AS (
              SELECT DISTINCT ON (t.vehicle_id, t.at) t.*, public.ST_SetSRID(public.ST_MakePoint(t.lon, t.lat), 4326)::public.geography AS point
              FROM unnest({ids}, {times}, {longitudes}, {latitudes}, {speeds}, {headings}) AS t(vehicle_id, at, lon, lat, speed, heading)
              JOIN fleetly.vehicle v ON v.agency_id = {agencyId} AND v.id = t.vehicle_id AND v.status = 'Active'
              ORDER BY t.vehicle_id, t.at),
            history AS (
              INSERT INTO fleetly.vehicle_position (agency_id, vehicle_id, recorded_at, location, speed_kmh, heading)
              SELECT {agencyId}, vehicle_id, at, point, speed, heading FROM incoming ON CONFLICT DO NOTHING)
            INSERT INTO fleetly.vehicle_last_position AS last (agency_id, vehicle_id, recorded_at, location, speed_kmh, heading, stopped_since)
            SELECT DISTINCT ON (vehicle_id) {agencyId}, vehicle_id, at, point, speed, heading, CASE WHEN speed < {StoppedBelowKmh} THEN at END
            FROM incoming ORDER BY vehicle_id, at DESC
            ON CONFLICT (agency_id, vehicle_id) DO UPDATE SET recorded_at = excluded.recorded_at, location = excluded.location,
              speed_kmh = excluded.speed_kmh, heading = excluded.heading,
              stopped_since = CASE WHEN excluded.speed_kmh < {StoppedBelowKmh} THEN coalesce(last.stopped_since, excluded.recorded_at) END
            WHERE last.recorded_at < excluded.recorded_at
            RETURNING vehicle_id AS "VehicleId", public.ST_X(location::public.geometry) AS "Longitude", public.ST_Y(location::public.geometry) AS "Latitude",
              speed_kmh AS "SpeedKmh", heading AS "Heading", recorded_at AS "At"
            """).ToListAsync(ct);

        if (saved.Count > 0)
        {
            if (await RefreshAlertsAsync(saved.ConvertAll(row => row.VehicleId), now, ct) > 0)
            {
                live.AlertsChangedAfterCommit(session);
            }

            var message = saved.ConvertAll(row => new LivePosition(row.VehicleId, row.Longitude, row.Latitude, row.SpeedKmh, row.Heading, row.At));
            session.AfterCommit(_ => live.SendPositionsAsync(agencyId, message));
        }

        await session.CommitAsync(ct);
        return new BatchResult(saved.Count, live.IsWatched(agencyId));
    }

    /// <summary>
    /// Compares the last positions with the rules of the agency. An alert opens when a rule is broken and closes when the
    /// car is back in order: one row, however many positions. The unique index of the table forbids a second one.
    /// </summary>
    private async Task<int> RefreshAlertsAsync(List<Guid> vehicles, DateTimeOffset now, CancellationToken ct)
    {
        var agencyId = session.AgencyId;
        var ids = vehicles.ToArray();
        var at = now.UtcDateTime;
        return (await db.Database.SqlQuery<int>($"""
            WITH state AS (
              SELECT p.vehicle_id, p.speed_kmh, p.stopped_since, p.location, a.speed_limit_kmh, a.idle_alert_minutes,
                EXISTS (SELECT 1 FROM fleetly.reservation r WHERE r.agency_id = p.agency_id AND r.vehicle_id = p.vehicle_id AND r.status = 'InProgress') AS rented
              FROM fleetly.vehicle_last_position p JOIN fleetly.agency a ON a.id = p.agency_id
              WHERE p.agency_id = {agencyId} AND p.vehicle_id = ANY ({ids})),
            rules AS (
              SELECT vehicle_id, 'Speed' AS kind, speed_kmh > speed_limit_kmh AS broken, speed_kmh <= speed_limit_kmh - 5 AS back,
                jsonb_build_object('speed', speed_kmh::text, 'limit', speed_limit_kmh::text) AS details FROM state
              UNION ALL
              SELECT vehicle_id, 'Idle', rented AND stopped_since < {at}::timestamptz - make_interval(mins => idle_alert_minutes), stopped_since IS NULL OR NOT rented,
                jsonb_build_object('minutes', idle_alert_minutes::text) FROM state
              UNION ALL
              SELECT s.vehicle_id, 'Geofence', zones.total > 0 AND NOT zones.inside, zones.total = 0 OR zones.inside, jsonb_build_object()
              FROM state s CROSS JOIN LATERAL (
                SELECT count(*) AS total, coalesce(bool_or(public.ST_Intersects(g.area, s.location::public.geometry)), false) AS inside
                FROM fleetly.geofence g WHERE g.agency_id = {agencyId}) zones),
            closed AS (
              UPDATE fleetly.alert a SET closed_at = {at} FROM rules r
              WHERE a.agency_id = {agencyId} AND a.vehicle_id = r.vehicle_id AND a.kind = r.kind AND a.closed_at IS NULL AND r.back RETURNING 1),
            opened AS (
              INSERT INTO fleetly.alert (agency_id, vehicle_id, kind, subject, details, opened_at)
              SELECT {agencyId}, vehicle_id, kind, '', details, {at} FROM rules WHERE broken
              ON CONFLICT (agency_id, vehicle_id, kind, subject) WHERE closed_at IS NULL DO NOTHING RETURNING 1)
            SELECT ((SELECT count(*) FROM closed) + (SELECT count(*) FROM opened))::int AS "Value"
            """).ToListAsync(ct))[0];
    }

    private static ApiException Refused() => new(StatusCodes.Status401Unauthorized, "BAD_DEVICE_KEY", "The key of the device is wrong.");
}
