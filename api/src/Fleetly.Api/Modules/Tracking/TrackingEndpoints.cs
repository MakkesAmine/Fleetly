using System.ComponentModel.DataAnnotations;
using Fleetly.Api.Modules.Office;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Tracking;

public sealed record MapVehicle(
    Guid Id, string Name, string Plate, VehicleBody Body, string Paint, double Longitude, double Latitude, int SpeedKmh, int Heading,
    DateTimeOffset At, DateTimeOffset? StoppedSince, Guid? ReservationId, string? ReservationCode, string? CustomerName, DateTimeOffset? ReturnAt);

public sealed record GeofenceDto(Guid Id, string Name, string Area);

public sealed record MapDto(DateTimeOffset Now, int SpeedLimitKmh, IReadOnlyList<MapVehicle> Vehicles, IReadOnlyList<GeofenceDto> Zones);

public sealed record TrackPoint(double Longitude, double Latitude, int SpeedKmh, DateTimeOffset At);

public sealed record GeofenceRequest(
    [Required, StringLength(60, MinimumLength = 1)] string Name, [Required, MinLength(3), MaxLength(200)] IReadOnlyList<double[]> Corners);

internal static class TrackingEndpoints
{
    public const string KeyHeader = "X-Device-Key";

    public static void MapTracking(this IEndpointRouteBuilder api, IEndpointRouteBuilder office)
    {
        // Machine side: a key per agency, no cookie, so no antiforgery token.
        var devices = api.MapGroup("/tracking").WithTags("Tracking").WithMetadata(new Audience("device"));
        devices.MapGet("/orders", GetOrders);
        devices.MapPost("/positions", SavePositions);

        office.MapGet("/map", GetMap);
        office.MapGet("/vehicles/{id:guid}/track", GetTrack);
        office.MapPost("/zones", AddZone);
        office.MapDelete("/zones/{id:guid}", RemoveZone);
    }

    private static async Task<Ok<TrackingOrders>> GetOrders([FromHeader(Name = KeyHeader)] string? key, TrackingService tracking, CancellationToken ct)
    {
        await tracking.OpenAsync(key, ct);
        return TypedResults.Ok(await tracking.OrdersAsync(ct));
    }

    private static async Task<Ok<BatchResult>> SavePositions(
        [FromHeader(Name = KeyHeader)] string? key, PositionBatch batch, TrackingService tracking, CancellationToken ct)
    {
        await tracking.OpenAsync(key, ct);
        return TypedResults.Ok(await tracking.SaveAsync(batch, ct));
    }

    private sealed record MapRow(
        Guid Id, string Name, string Plate, string Body, string Paint, double Longitude, double Latitude, int SpeedKmh, int Heading,
        DateTimeOffset At, DateTimeOffset? StoppedSince, Guid? ReservationId, string? ReservationCode, string? CustomerName, DateTimeOffset? ReturnAt);

    private static async Task<Ok<MapDto>> GetMap(FleetlyDb db, TenantSession session, CurrentAgency current, TimeProvider clock, CancellationToken ct)
    {
        var agencyId = session.AgencyId;
        var vehicles = await db.Database.SqlQuery<MapRow>($"""
            SELECT v.id AS "Id", v.name AS "Name", v.plate AS "Plate", v.body AS "Body", v.paint AS "Paint",
              public.ST_X(p.location::public.geometry) AS "Longitude", public.ST_Y(p.location::public.geometry) AS "Latitude",
              p.speed_kmh AS "SpeedKmh", p.heading AS "Heading", p.recorded_at AS "At", p.stopped_since AS "StoppedSince",
              r.id AS "ReservationId", r.code AS "ReservationCode", c.full_name AS "CustomerName", r.ends_at AS "ReturnAt"
            FROM fleetly.vehicle_last_position p
            JOIN fleetly.vehicle v ON v.agency_id = p.agency_id AND v.id = p.vehicle_id AND v.status = 'Active'
            LEFT JOIN fleetly.reservation r ON r.agency_id = p.agency_id AND r.vehicle_id = p.vehicle_id AND r.status = 'InProgress'
            LEFT JOIN fleetly.customer c ON c.agency_id = r.agency_id AND c.id = r.customer_id
            WHERE p.agency_id = {agencyId} ORDER BY v.name, v.plate
            """).ToListAsync(ct);
        return TypedResults.Ok(new MapDto(clock.GetUtcNow(), current.Value.SpeedLimitKmh, vehicles.ConvertAll(row => new MapVehicle(row.Id, row.Name, row.Plate,
            Enum.Parse<VehicleBody>(row.Body), row.Paint, row.Longitude, row.Latitude, row.SpeedKmh, row.Heading, row.At, row.StoppedSince,
            row.ReservationId, row.ReservationCode, row.CustomerName, row.ReturnAt)), await db.Database.SqlQuery<GeofenceDto>($"""
            SELECT id AS "Id", name AS "Name", public.ST_AsGeoJSON(area, 5) AS "Area" FROM fleetly.geofence WHERE agency_id = {agencyId} ORDER BY name
            """).ToListAsync(ct)));
    }

    private static async Task<Ok<List<TrackPoint>>> GetTrack(
        Guid id, [Range(1, 48)] int hours, FleetlyDb db, TenantSession session, TimeProvider clock, CancellationToken ct)
    {
        var agencyId = session.AgencyId;
        var since = clock.GetUtcNow().AddHours(-hours).UtcDateTime;
        // One point every twenty seconds is enough to draw a line.
        return TypedResults.Ok(await db.Database.SqlQuery<TrackPoint>($"""
            SELECT * FROM (
              SELECT DISTINCT ON (floor(extract(epoch FROM recorded_at) / 20)) public.ST_X(location::public.geometry) AS "Longitude",
                public.ST_Y(location::public.geometry) AS "Latitude", speed_kmh AS "SpeedKmh", recorded_at AS "At"
              FROM fleetly.vehicle_position WHERE agency_id = {agencyId} AND vehicle_id = {id} AND recorded_at >= {since}
              ORDER BY floor(extract(epoch FROM recorded_at) / 20) DESC, recorded_at DESC LIMIT 3000) points ORDER BY "At"
            """).ToListAsync(ct));
    }

    private static async Task<Ok<Guid>> AddZone(GeofenceRequest request, FleetlyDb db, TenantSession session, AuditLog audit, CancellationToken ct)
    {
        if (request.Corners.Any(corner => corner is not [>= -180 and <= 180, >= -90 and <= 90]))
        {
            throw ApiException.Invalid("INVALID_VALUE", "A corner is a longitude and a latitude.");
        }

        var agencyId = session.AgencyId;
        var id = Guid.CreateVersion7();
        var longitudes = request.Corners.Append(request.Corners[0]).Select(corner => corner[0]).ToArray();
        var latitudes = request.Corners.Append(request.Corners[0]).Select(corner => corner[1]).ToArray();
        var valid = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO fleetly.geofence (agency_id, id, name, area)
            SELECT {agencyId}, {id}, {request.Name.Trim()}, area FROM (
              SELECT public.ST_SetSRID(public.ST_MakePolygon(public.ST_MakeLine(public.ST_MakePoint(lon, lat) ORDER BY n)), 4326) AS area
              FROM unnest({longitudes}, {latitudes}) WITH ORDINALITY AS corner(lon, lat, n)) shape WHERE public.ST_IsValid(area)
            """, ct);
        if (valid == 0)
        {
            throw ApiException.Invalid("ZONE_CROSSES", "The sides of the zone cross each other.");
        }

        audit.Write("zone.added", request.Name.Trim());
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(id);
    }

    private static async Task<NoContent> RemoveZone(Guid id, FleetlyDb db, TenantSession session, AuditLog audit, CancellationToken ct)
    {
        var agencyId = session.AgencyId;
        if (await db.Database.ExecuteSqlAsync($"DELETE FROM fleetly.geofence WHERE agency_id = {agencyId} AND id = {id}", ct) == 0)
        {
            throw ApiException.NotFound("zone");
        }

        audit.Write("zone.removed", id.ToString());
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }
}
