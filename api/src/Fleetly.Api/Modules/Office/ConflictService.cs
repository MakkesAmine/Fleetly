using Fleetly.Api.Modules.Rental;
using Fleetly.Api.Modules.Tracking;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Booking;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Office;

public sealed record ReplacementOption(Guid VehicleId, string Name, string Plate, VehicleBody Body, string Paint, string ClassName, Gearbox Gearbox);

public sealed record AffectedReservation(OfficeReservation Reservation, IReadOnlyList<ReplacementOption> Options, Guid? ProposedVehicleId);

/// <summary>What happens if this car is not available. Nothing is written yet.</summary>
public sealed record ImpactPreview(
    Guid VehicleId, DateTimeOffset From, DateTimeOffset To, IReadOnlyList<AffectedReservation> Affected, OfficeReservation? OnTheRoad,
    WorkshopStay? AlreadyBlocked);

/// <summary>A car that is already off the road for some of these days.</summary>
public sealed record WorkshopStay(DateTimeOffset From, DateTimeOffset To, string Title);

/// <summary>A car for each reservation, or none: the agency then cancels and refunds everything.</summary>
public sealed record Resolution(Guid ReservationId, Guid? VehicleId);

/// <summary>
/// A car breaks down, comes back late or goes to the workshop: its next customers must be moved. All the changes are
/// made in one transaction, or none.
/// </summary>
internal sealed class ConflictService(
    FleetlyDb db, TenantSession session, ReservationService reservations, LiveUpdates live, AuditLog audit)
{
    private const int MaxOptions = 6;

    private sealed record Line(Guid Id, Guid VehicleId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, Guid? ReservationId, string Title);

    private sealed record Need(OfficeReservation Reservation, DateTimeOffset EndsWithPreparation, ReplacementNeed Rules);

    private sealed record Situation(
        IReadOnlyList<Need> Affected, OfficeReservation? OnTheRoad, WorkshopStay? AlreadyBlocked, IReadOnlyList<ReplacementCandidate> Cars,
        IReadOnlyDictionary<Guid, ReplacementOption> Cards, ILookup<Guid, Line> Calendar);

    public async Task<ImpactPreview> PreviewAsync(
        Agency agency, Guid vehicleId, DateTimeOffset from, DateTimeOffset to, Guid? except, CancellationToken ct)
    {
        var situation = await ReadAsync(agency, vehicleId, from, to, except, ct);
        var options = situation.Affected.ToDictionary(need => need.Reservation.Id, need => Options(situation, need).ToList());

        // The reservation with the fewest choices picks first, and a proposed car is not proposed twice for the same days.
        var taken = new List<(Guid Vehicle, DateTimeOffset From, DateTimeOffset To)>();
        var proposed = new Dictionary<Guid, Guid?>();
        foreach (var need in situation.Affected.OrderBy(need => options[need.Reservation.Id].Count).ThenBy(need => need.Reservation.StartsAt))
        {
            var choice = options[need.Reservation.Id].Find(car => !taken.Exists(row =>
                row.Vehicle == car.VehicleId && row.From < need.EndsWithPreparation && need.Reservation.StartsAt < row.To));
            proposed[need.Reservation.Id] = choice?.VehicleId;
            if (choice is not null)
            {
                taken.Add((choice.VehicleId, need.Reservation.StartsAt, need.EndsWithPreparation));
            }
        }

        return new ImpactPreview(vehicleId, from, to,
            [.. situation.Affected.Select(need => new AffectedReservation(need.Reservation,
                Shortlist(options[need.Reservation.Id], proposed[need.Reservation.Id]), proposed[need.Reservation.Id]))],
            situation.OnTheRoad, situation.AlreadyBlocked);
    }

    /// <summary>
    /// Moves or cancels every reservation of this car between two dates, then lets the caller take the place.
    /// The overlap rule of the calendar is checked once, at the end: two reservations may swap their cars.
    /// </summary>
    public async Task ResolveAsync(
        Agency agency, Guid vehicleId, DateTimeOffset from, DateTimeOffset to, Guid? except, IReadOnlyList<Resolution> resolutions,
        string reason, Action takePlace, CancellationToken ct)
    {
        await reservations.LockVehiclesAsync([vehicleId, .. resolutions.Select(row => row.VehicleId).OfType<Guid>()], ct);
        await reservations.ExpireUnpaidAsync(vehicleId, ct);
        var situation = await ReadAsync(agency, vehicleId, from, to, except, ct);
        if (situation.OnTheRoad is { } onTheRoad)
        {
            throw ApiException.Conflict("CAR_ON_THE_ROAD", "This car is with a customer: change their car first.",
                new Dictionary<string, object?> { ["reservationId"] = onTheRoad.Id, ["reservation"] = onTheRoad.Code });
        }

        if (situation.AlreadyBlocked is { } stay)
        {
            throw ApiException.Conflict("CAR_ALREADY_BLOCKED", "This car is already off the road for some of these days.",
                new Dictionary<string, object?> { ["from"] = stay.From, ["to"] = stay.To });
        }

        if (!situation.Affected.Select(need => need.Reservation.Id).ToHashSet().SetEquals(resolutions.Select(row => row.ReservationId))
            || resolutions.DistinctBy(row => row.ReservationId).Count() != resolutions.Count)
        {
            throw ApiException.Conflict("IMPACT_CHANGED", "The reservations of this car changed. Look at the list again.");
        }

        await db.Database.ExecuteSqlRawAsync("SET CONSTRAINTS fleetly.vehicle_booking_no_overlap DEFERRED", ct);
        foreach (var resolution in resolutions.OrderBy(row => row.ReservationId))
        {
            var need = situation.Affected.Single(row => row.Reservation.Id == resolution.ReservationId);
            var reservation = await reservations.LockAsync(resolution.ReservationId, ct);
            if (resolution.VehicleId is { } target)
            {
                Ensure(situation, need, target, vehicleId);
                await MoveAsync(agency, reservation, situation.Cards[target], need.Reservation.VehicleName, reason, ct);
            }
            else
            {
                await reservations.CancelAsync(agency, reservation, reason, byAgency: true, ct);
                audit.Write("reservation.cancelled", reservation.Code, ("reason", reason));
            }
        }

        takePlace();
        await db.SaveChangesAsync(ct);
        await CheckCalendarAsync(ct);
        live.CalendarChangedAfterCommit(session);
    }

    /// <summary>Gives another car to one reservation that has not started: the calendar is dragged, or the customer asks.</summary>
    public async Task MoveOneAsync(Agency agency, Guid reservationId, Guid target, CancellationToken ct)
    {
        var card = await db.OfficeView(row => row.Id == reservationId).SingleOrDefaultAsync(ct) ?? throw ApiException.NotFound("reservation");
        if (!await reservations.LockVehiclesAsync([card.VehicleId, target], ct))
        {
            throw ApiException.NotFound("vehicle");
        }

        await reservations.ExpireUnpaidAsync(target, ct);
        var reservation = await reservations.LockAsync(reservationId, ct);
        if (reservation.Status is not (ReservationStatus.Confirmed or ReservationStatus.PendingPayment))
        {
            throw ApiException.Conflict("RESERVATION_STARTED", "Only a reservation that has not started can be moved.");
        }

        if (reservation.VehicleId == target)
        {
            return;
        }

        var line = await db.Bookings.SingleAsync(row => row.ReservationId == reservationId && row.ReleasedAt == null, ct);
        var situation = await ReadAsync(agency, reservation.VehicleId, line.StartsAt, line.EndsAt, null, ct);
        Ensure(situation, situation.Affected.Single(need => need.Reservation.Id == reservationId), target, reservation.VehicleId);
        await MoveAsync(agency, reservation, situation.Cards[target], card.VehicleName, "moved", ct);
        await db.SaveChangesAsync(ct);
        live.CalendarChangedAfterCommit(session);
    }

    /// <summary>Checks the overlap rule now, while the answer can still explain it.</summary>
    public Task CheckCalendarAsync(CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync("SET CONSTRAINTS fleetly.vehicle_booking_no_overlap IMMEDIATE", ct);

    /// <summary>Can this car replace the one of a running rental, from now until the return?</summary>
    public async Task<ReplacementOption> EnsureSubstituteAsync(
        Agency agency, Reservation reservation, Guid target, DateTimeOffset from, CancellationToken ct)
    {
        var situation = await ReadAsync(agency, reservation.VehicleId, from, reservation.EndsAt, null, ct, running: reservation.Id);
        Ensure(situation, situation.Affected.Single(need => need.Reservation.Id == reservation.Id), target, reservation.VehicleId, from);
        return situation.Cards[target];
    }

    public async Task<IReadOnlyList<ReplacementOption>> SubstitutesAsync(Agency agency, Reservation reservation, DateTimeOffset from, CancellationToken ct)
    {
        var situation = await ReadAsync(agency, reservation.VehicleId, from, reservation.EndsAt, null, ct, running: reservation.Id);
        var need = situation.Affected.Single(row => row.Reservation.Id == reservation.Id);
        return [.. Options(situation, need, from).Take(MaxOptions)];
    }

    private async Task MoveAsync(
        Agency agency, Reservation reservation, ReplacementOption car, string previousName, string reason, CancellationToken ct)
    {
        await reservations.ReleaseAsync(reservation.Id, ct); // the old place first, then the new one
        reservation.MoveTo(car.VehicleId);
        db.Bookings.Add(reservations.Block(agency, reservation));
        reservations.Tell(reservation, CustomerMessageKind.VehicleChanged, ("from", previousName), ("to", car.Name));
        audit.Write("reservation.moved", reservation.Code, ("from", previousName), ("to", $"{car.Name} {car.Plate}"), ("reason", reason));
    }

    private static void Ensure(Situation situation, Need need, Guid target, Guid lostVehicle, DateTimeOffset? from = null)
    {
        var car = situation.Cars.SingleOrDefault(row => row.VehicleId == target);
        var obstacle = car is null || target == lostVehicle ? "Unavailable"
            : ReplacementRules.Obstacle(need.Rules, car)?.ToString();
        if (obstacle is not null)
        {
            throw ApiException.Conflict("UNSUITABLE_VEHICLE", "This car cannot replace the other.",
                new Dictionary<string, object?> { ["reason"] = obstacle, ["reservation"] = need.Reservation.Code });
        }

        if (!IsFree(situation, target, from ?? need.Reservation.StartsAt, need.EndsWithPreparation, situation.Affected))
        {
            throw ApiException.Conflict("VEHICLE_TAKEN", "This vehicle has just been booked for these dates.");
        }
    }

    private static List<ReplacementOption> Shortlist(List<ReplacementOption> options, Guid? proposed)
    {
        var list = options.Take(MaxOptions).ToList();
        if (proposed is { } id && !list.Exists(car => car.VehicleId == id))
        {
            list[^1] = options.Single(car => car.VehicleId == id);
        }

        return list;
    }

    private static IEnumerable<ReplacementOption> Options(Situation situation, Need need, DateTimeOffset? from = null) =>
        ReplacementRules.Order(need.Rules, situation.Cars.Where(car => car.VehicleId != need.Reservation.VehicleId))
            .Where(car => IsFree(situation, car.VehicleId, from ?? need.Reservation.StartsAt, need.EndsWithPreparation, []))
            .Select(car => situation.Cards[car.VehicleId]);

    /// <summary>The lines of the reservations that are being moved do not count: they leave their place.</summary>
    private static bool IsFree(Situation situation, Guid vehicle, DateTimeOffset from, DateTimeOffset to, IReadOnlyList<Need> leaving) =>
        !situation.Calendar[vehicle].Any(line => line.StartsAt < to && line.EndsAt > from
            && !leaving.Any(need => need.Reservation.Id == line.ReservationId));

    private async Task<Situation> ReadAsync(
        Agency agency, Guid vehicleId, DateTimeOffset from, DateTimeOffset to, Guid? except, CancellationToken ct, Guid? running = null)
    {
        var hit = await db.Bookings
            .Where(line => line.VehicleId == vehicleId && line.ReleasedAt == null && line.StartsAt < to && line.EndsAt > from
                && line.ReservationId != null && line.ReservationId != except)
            .Select(line => line.ReservationId!.Value).ToListAsync(ct);
        var cards = await db.OfficeView(row => hit.Contains(row.Id)
            && (row.Status == ReservationStatus.Confirmed || row.Status == ReservationStatus.InProgress
                || row.Status == ReservationStatus.PendingPayment)
            && row.VehicleId == vehicleId).ToListAsync(ct);
        var affected = cards.Where(card => card.Id == running || card.Status != ReservationStatus.InProgress).ToList();
        var onTheRoad = cards.Find(card => card.Status == ReservationStatus.InProgress && card.Id != running);

        var ids = affected.ConvertAll(card => card.Id);
        var drivers = (await db.Drivers.Where(row => ids.Contains(row.ReservationId)).ToListAsync(ct)).ToLookup(row => row.ReservationId);
        var classes = await db.Classes.ToDictionaryAsync(row => row.Id, ct);
        var promised = await db.Reservations.Where(row => ids.Contains(row.Id))
            .Select(row => new { row.Id, row.PromisedClassId, row.PromisedGearbox }).ToDictionaryAsync(row => row.Id, ct);
        var vehicles = await db.Vehicles.Where(row => row.Status == VehicleStatus.Active).ToListAsync(ct);
        var preparation = TimeSpan.FromMinutes(agency.PreparationMinutes);

        var first = affected.Select(card => card.StartsAt).Append(from).Min();
        var last = affected.Select(card => card.EndsAt + preparation).Append(to).Max();
        var calendar = (await db.Bookings.Where(line => line.ReleasedAt == null && line.EndsAt > first && line.StartsAt < last)
            .Select(line => new Line(line.Id, line.VehicleId, line.StartsAt, line.EndsAt, line.ReservationId, line.Title)).ToListAsync(ct))
            .ToLookup(line => line.VehicleId);

        return new Situation(
            [.. affected.Select(card => new Need(card, card.EndsAt + preparation, new ReplacementNeed(
                classes[promised[card.Id].PromisedClassId].Category, classes[promised[card.Id].PromisedClassId].Rank, promised[card.Id].PromisedGearbox,
                [.. drivers[card.Id].Select(driver => new DriverIdentity(driver.BirthDate, driver.LicenseIssuedOn))],
                agency.LocalDay(card.StartsAt), agency.LocalDay(card.EndsAt))))],
            onTheRoad,
            calendar[vehicleId].Where(line => line.ReservationId is null && line.StartsAt < to && line.EndsAt > from)
                .OrderByDescending(line => line.EndsAt).Select(line => new WorkshopStay(line.StartsAt, line.EndsAt, line.Title)).FirstOrDefault(),
            [.. vehicles.Select(car => new ReplacementCandidate(car.Id, car.Name, classes[car.ClassId].Category, classes[car.ClassId].Rank,
                classes[car.ClassId].DailyRateMillimes, car.Gearbox, classes[car.ClassId].MinDriverAge, classes[car.ClassId].MinLicenseYears,
                car.OperationEndsOn, car.PapersValidUntil))],
            vehicles.ToDictionary(car => car.Id, car => new ReplacementOption(car.Id, car.Name, car.Plate, car.Body, car.Paint,
                classes[car.ClassId].Name, car.Gearbox)),
            calendar);
    }
}
