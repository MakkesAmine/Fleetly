using System.ComponentModel.DataAnnotations;
using Fleetly.Api.Modules.Payments;
using Fleetly.Api.Modules.Rental;
using Fleetly.Api.Modules.Tracking;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Booking;
using Fleetly.Domain.Contracts;
using Fleetly.Domain.Fleet;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Office;

public sealed record CalendarVehicle(
    Guid Id, string Name, string Plate, VehicleBody Body, string Paint, string? PhotoKey, string ClassName, int ClassRank, Gearbox Gearbox,
    DateOnly OperationEndsOn, DateOnly? PapersValidUntil);

public sealed record CalendarLine(
    Guid Id, Guid VehicleId, BookingKind Kind, DateTimeOffset StartsAt, DateTimeOffset EndsAt, DateTimeOffset? RentalEndsAt,
    Guid? ReservationId, string? Code, string? CustomerName, ReservationStatus? Status, string Title);

public sealed record CalendarDto(
    DateTimeOffset From, DateTimeOffset To, DateTimeOffset Now, IReadOnlyList<CalendarVehicle> Vehicles, IReadOnlyList<CalendarLine> Lines);

/// <summary>A reservation that will go wrong if nobody acts: its car is still out, or its papers expire before the return.</summary>
public sealed record RiskDto(string Reason, OfficeReservation Reservation, string? LateCode);

/// <summary>What a new agency still has to do before its first rental.</summary>
public sealed record FirstSteps(bool Vehicle, bool Bank, bool Team);

/// <summary>FirstSteps: for the administrator, until the first reservation.</summary>
public sealed record TodayDto(
    DateTimeOffset Now, DateOnly Day, IReadOnlyList<OfficeReservation> Departures, IReadOnlyList<OfficeReservation> Returns,
    IReadOnlyList<OfficeReservation> Late, IReadOnlyList<OfficeReservation> Unpaid, IReadOnlyList<RiskDto> Risks, int Fleet, int OnTheRoad, int InWorkshop, int OpenAlerts,
    FirstSteps? FirstSteps);

public sealed record ReservationPage(IReadOnlyList<OfficeReservation> Items, string? Next);

public sealed record DeskBookingRequest(
    Guid VehicleId, DateTimeOffset From, DateTimeOffset To, [Required, RegularExpression("fr|en")] string Locale,
    Guid? CustomerId, [Required] CustomerInput Customer, PaymentInput? Payment = null);

public sealed record MoveRequest(Guid VehicleId);

public sealed record CancelRequest([Required, StringLength(200, MinimumLength = 3)] string Reason);

public sealed record ImpactRequest(DateTimeOffset From, DateTimeOffset To);

public sealed record BlockRequest(
    BookingKind Kind, DateTimeOffset From, DateTimeOffset To, [Required, StringLength(120, MinimumLength = 2)] string Title,
    Guid? DamageCaseId, [Required, MaxLength(100)] IReadOnlyList<Resolution> Resolutions);

public sealed record BlockEndRequest(DateTimeOffset EndsAt);

public sealed record LatenessRequest(DateTimeOffset ExpectedReturn, [Required, MaxLength(100)] IReadOnlyList<Resolution> Resolutions);

internal static class CalendarEndpoints
{
    private const int PageSize = 40;

    public static void MapCalendar(this IEndpointRouteBuilder office)
    {
        office.MapGet("/today", GetToday);
        office.MapGet("/calendar", GetCalendar);
        office.MapGet("/reservations", List);
        office.MapPost("/reservations", BookAtDesk);
        office.MapGet("/reservations/{id:guid}", Get);
        office.MapPost("/reservations/{id:guid}/cancellation", Cancel);
        office.MapPut("/reservations/{id:guid}/vehicle", Move);
        office.MapPost("/reservations/{id:guid}/lateness/impact", PreviewLateness);
        office.MapPost("/reservations/{id:guid}/lateness", DeclareLateness);
        office.MapPost("/vehicles/{id:guid}/impact", PreviewBlock);
        office.MapPost("/vehicles/{id:guid}/blocks", Block);
        office.MapPut("/blocks/{id:guid}", MoveBlockEnd);
        office.MapDelete("/blocks/{id:guid}", ReleaseBlock);
    }

    private static async Task<Ok<TodayDto>> GetToday(FleetlyDb db, TenantSession session, CurrentAgency current, TimeProvider clock, CancellationToken ct)
    {
        var agency = current.Value;
        var now = clock.GetUtcNow();
        var day = agency.LocalDay(now);
        var tomorrow = agency.At(day.AddDays(1), TimeOnly.MinValue);
        var tolerance = TimeSpan.FromMinutes(agency.LateToleranceMinutes);

        var departures = await db.OfficeView(row => row.Status == ReservationStatus.Confirmed && row.StartsAt < tomorrow).ToListAsync(ct);
        var running = await db.OfficeView(row => row.Status == ReservationStatus.InProgress).ToListAsync(ct);
        var late = running.Where(row => row.EndsAt + tolerance < now).OrderBy(row => row.EndsAt).ToList();
        var soon = now.AddDays(14);
        var next = await db.OfficeView(row => row.Status == ReservationStatus.Confirmed && row.StartsAt < soon).ToListAsync(ct);
        var unpaid = await db.OfficeView(row => row.Status == ReservationStatus.PendingPayment).ToListAsync(ct);
        var papers = await db.Vehicles.Where(row => row.Status == VehicleStatus.Active)
            .Select(row => new { row.Id, row.PapersValidUntil }).ToDictionaryAsync(row => row.Id, row => row.PapersValidUntil, ct);

        var preparation = TimeSpan.FromMinutes(agency.PreparationMinutes);
        var risks = new List<RiskDto>();
        foreach (var reservation in next)
        {
            if (late.Find(row => row.VehicleId == reservation.VehicleId && now + preparation > reservation.StartsAt) is { } blocking)
            {
                risks.Add(new RiskDto("CarStillOut", reservation, blocking.Code));
            }
            else if (papers.GetValueOrDefault(reservation.VehicleId) is not { } validUntil || validUntil < agency.LocalDay(reservation.EndsAt))
            {
                risks.Add(new RiskDto("PapersExpire", reservation, null));
            }
        }

        var workshop = await db.Bookings.CountAsync(line => line.Kind != BookingKind.Rental && line.ReleasedAt == null
            && line.StartsAt <= now && line.EndsAt > now, ct);
        return TypedResults.Ok(new TodayDto(now, day, departures,
            [.. running.Where(row => row.EndsAt < tomorrow).OrderBy(row => row.EndsAt)], late,
            // A transfer the customer says is made is looked up first.
            [.. unpaid.OrderBy(row => row.TransferDeclaredAt is null).ThenBy(row => row.StartsAt)], risks, papers.Count, running.Count, workshop,
            await db.Alerts.CountAsync(row => row.ClosedAt == null && row.AcknowledgedAt == null, ct),
            session.MemberRole == MemberRole.Admin && !await db.Reservations.AnyAsync(ct)
                ? new FirstSteps(papers.Count > 0, agency.AcceptsTransfer, await db.Members.CountAsync(ct) > 1 || await db.Invitations.AnyAsync(ct))
                : null));
    }

    private static async Task<Ok<CalendarDto>> GetCalendar(
        DateOnly from, [Range(1, 62)] int days, FleetlyDb db, CurrentAgency current, TimeProvider clock, CancellationToken ct)
    {
        var agency = current.Value;
        var start = agency.At(from, TimeOnly.MinValue);
        var end = agency.At(from.AddDays(days), TimeOnly.MinValue);
        var vehicles = await (from vehicle in db.Vehicles
                              where vehicle.Status == VehicleStatus.Active
                              join vehicleClass in db.Classes on vehicle.ClassId equals vehicleClass.Id
                              orderby vehicleClass.Rank, vehicle.Name, vehicle.Plate
                              select new CalendarVehicle(vehicle.Id, vehicle.Name, vehicle.Plate, vehicle.Body, vehicle.Paint, vehicle.PhotoKey, vehicleClass.Name,
                                  vehicleClass.Rank, vehicle.Gearbox, vehicle.OperationEndsOn, vehicle.PapersValidUntil)).ToListAsync(ct);
        var lines = await (from line in db.Bookings
                           where line.ReleasedAt == null && line.EndsAt > start && line.StartsAt < end
                           join reservation in db.Reservations on line.ReservationId equals (Guid?)reservation.Id into found
                           from reservation in found.DefaultIfEmpty()
                           join customer in db.Customers on reservation.CustomerId equals customer.Id into people
                           from customer in people.DefaultIfEmpty()
                           orderby line.StartsAt
                           select new CalendarLine(line.Id, line.VehicleId, line.Kind, line.StartsAt, line.EndsAt,
                               reservation == null ? null : reservation.VehicleId == line.VehicleId ? reservation.EndsAt : line.EndsAt,
                               line.ReservationId, reservation == null ? null : reservation.Code, customer == null ? null : customer.FullName,
                               reservation == null ? null : reservation.Status, line.Title)).ToListAsync(ct);
        return TypedResults.Ok(new CalendarDto(start, end, clock.GetUtcNow(), vehicles, lines));
    }

    /// <summary>Most recent departures first. "after" carries the last row of the previous page, so nothing is skipped or read twice.</summary>
    private static async Task<Ok<ReservationPage>> List(
        ReservationStatus? status, [StringLength(80)] string? search, string? after, FleetlyDb db, CancellationToken ct)
    {
        var (beforeDate, beforeId) = Cursor.Read(after);
        var text = search?.Trim() ?? "";
        var pattern = $"%{text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
        var query = from reservation in db.Reservations
                    where (status == null || reservation.Status == status)
                        && (beforeDate == null || reservation.StartsAt < beforeDate
                            || (reservation.StartsAt == beforeDate && reservation.Id.CompareTo(beforeId) < 0))
                    join customer in db.Customers on reservation.CustomerId equals customer.Id
                    join vehicle in db.Vehicles on reservation.VehicleId equals vehicle.Id
                    join vehicleClass in db.Classes on vehicle.ClassId equals vehicleClass.Id
                    join account in db.Accounts on reservation.Id equals account.ReservationId
                    where text == "" || EF.Functions.ILike(reservation.Code, pattern) || EF.Functions.ILike(customer.FullName, pattern)
                        || EF.Functions.ILike(vehicle.Plate, pattern)
                    orderby reservation.StartsAt descending, reservation.Id descending
                    select new OfficeReservation(reservation.Id, reservation.Code, reservation.Status, reservation.Source, reservation.StartsAt,
                        reservation.EndsAt, customer.Id, customer.FullName, customer.Phone, vehicle.Id, vehicle.Name, vehicle.Plate, vehicle.Body,
                        vehicle.Paint, vehicle.PhotoKey, vehicleClass.Name, reservation.TotalMillimes, reservation.ExpiresAt,
                        reservation.PaymentPlan, reservation.PaymentWay, reservation.AdvanceMillimes, account.DueMillimes - account.ReceivedMillimes,
                        reservation.TransferReference, reservation.TransferDeclaredAt);
        var rows = await query.Take(PageSize + 1).ToListAsync(ct);
        var more = rows.Count > PageSize;
        var page = more ? rows[..PageSize] : rows;
        return TypedResults.Ok(new ReservationPage(page, more ? Cursor.Write(page[^1].StartsAt, page[^1].Id) : null));
    }

    private static async Task<Ok<OfficeReservationDetail>> Get(Guid id, FleetlyDb db, CurrentAgency current, TimeProvider clock, CancellationToken ct) =>
        TypedResults.Ok(await DetailAsync(id, db, clock, ct));

    public static async Task<OfficeReservationDetail> DetailAsync(Guid id, FleetlyDb db, TimeProvider clock, CancellationToken ct)
    {
        var card = await db.OfficeView(row => row.Id == id).SingleOrDefaultAsync(ct) ?? throw ApiException.NotFound("reservation");
        var reservation = await db.Reservations.SingleAsync(row => row.Id == id, ct);
        var customer = await db.Customers.SingleAsync(row => row.Id == reservation.CustomerId, ct);
        var vehicle = await db.Vehicles.SingleAsync(row => row.Id == reservation.VehicleId, ct);
        var contract = await db.Contracts.SingleOrDefaultAsync(row => row.ReservationId == id, ct);
        var terms = await db.Terms.OrderByDescending(row => row.Version).FirstAsync(ct);
        var now = clock.GetUtcNow();
        return new OfficeReservationDetail(card,
            new CustomerCard(customer.Id, customer.FullName, customer.Email, customer.Phone, customer.Address, customer.City,
                customer.BirthDate, customer.LicenseNumber, customer.LicenseIssuedOn, customer.Document(), customer.WhatsappAgreedAt != null),
            (await db.Drivers.Where(row => row.ReservationId == id).OrderByDescending(row => row.IsMain).ThenBy(row => row.FullName).ToListAsync(ct))
                .ConvertAll(row => new DriverDto(row.Id, row.FullName, row.BirthDate, row.LicenseNumber, row.LicenseIssuedOn, row.IsMain, row.Document())),
            reservation.Quote, reservation.DepositMillimes,
            await db.Deposits.Where(row => row.ReservationId == id)
                .Select(row => new DepositDto(row.Status, row.AmountMillimes, row.KeptMillimes, row.Reason)).SingleOrDefaultAsync(ct),
            contract is null ? null : new ContractDto(contract.Status, contract.Number, contract.SignedAt, contract.SignatureMethod, contract.ContentSha256,
                contract.Form ?? ContractForm.Default(await db.Agencies.SingleAsync(row => row.Id == reservation.AgencyId, ct), vehicle.Fuel),
                contract.Form is not null && customer.Document() is not null,
                await db.ContractLinks.Where(row => row.ReservationId == id && row.ExpiresAt > now).OrderByDescending(row => row.CreatedAt)
                    .Select(row => new ContractLinkState(row.ExpiresAt, row.OpenedAt)).FirstOrDefaultAsync(ct)),
            vehicle.OdometerKm, vehicle.FuelEighths, vehicle.PapersValidUntil,
            await db.OpenMarksAsync(vehicle.Id, ct),
            await db.Handovers.Where(row => row.ReservationId == id).OrderBy(row => row.At)
                .Select(row => new HandoverDto(row.Direction, row.VehicleId, row.At, row.OdometerKm, row.FuelEighths, row.Note)).ToListAsync(ct),
            (await db.AccountAsync(id, ct)).ToDto(), await db.BankAsync(ct), await db.PaymentsOfAsync(id, ct),
            await db.DocumentLinksAsync(id, ct), await db.MessagesOfAsync(reservation.AgencyId, id, ct),
            terms.BodyIn(reservation.Locale),
            await db.Reservations.Where(row => row.VehicleId == vehicle.Id && row.Id != id && row.Status == ReservationStatus.Confirmed && row.StartsAt > now)
                .OrderBy(row => row.StartsAt).Select(row => (DateTimeOffset?)row.StartsAt).FirstOrDefaultAsync(ct));
    }

    private static async Task<Ok<OfficeReservationDetail>> BookAtDesk(
        [FromHeader(Name = "Idempotency-Key")] Guid idempotencyKey, DeskBookingRequest request, FleetlyDb db, TenantSession session,
        CurrentAgency current, BookingService bookings, AuditLog audit, TimeProvider clock, CancellationToken ct)
    {
        var reservation = await bookings.BookAtDeskAsync(current.Value, session.UserId!.Value, idempotencyKey, request.VehicleId,
            request.From, request.To, request.Locale, request.Customer, request.CustomerId, request.Payment, ct);
        audit.Write("reservation.created", reservation.Code);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(await DetailAsync(reservation.Id, db, clock, ct));
    }

    private static async Task<Ok<long>> Cancel(
        Guid id, CancelRequest request, FleetlyDb db, CurrentAgency current, ReservationService reservations, AuditLog audit, CancellationToken ct)
    {
        var reservation = await reservations.LockAsync(id, ct);
        var refund = await reservations.CancelAsync(current.Value, reservation, request.Reason.Trim(), byAgency: true, ct);
        audit.Write("reservation.cancelled", reservation.Code, ("reason", request.Reason.Trim()));
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(refund);
    }

    private static async Task<NoContent> Move(Guid id, MoveRequest request, CurrentAgency current, ConflictService conflicts, CancellationToken ct)
    {
        await conflicts.MoveOneAsync(current.Value, id, request.VehicleId, ct);
        return TypedResults.NoContent();
    }

    // ------------------------------------------------------------ late return

    private static async Task<(Reservation Reservation, VehicleBooking Line, DateTimeOffset To)> ReadLateAsync(
        Guid id, DateTimeOffset expected, FleetlyDb db, Agency agency, CancellationToken ct)
    {
        var reservation = await db.Reservations.SingleOrDefaultAsync(row => row.Id == id && row.Status == ReservationStatus.InProgress, ct)
            ?? throw ApiException.NotFound("reservation");
        var line = await db.Bookings.AsTracking()
            .SingleAsync(row => row.ReservationId == id && row.VehicleId == reservation.VehicleId && row.ReleasedAt == null, ct);
        var to = expected.AddMinutes(agency.PreparationMinutes);
        return expected > reservation.EndsAt && expected < reservation.EndsAt.AddDays(30)
            ? (reservation, line, to)
            : throw ApiException.Invalid("INVALID_PERIOD", "The expected return must be after the planned one.");
    }

    private static async Task<Ok<ImpactPreview>> PreviewLateness(
        Guid id, ImpactRequest request, FleetlyDb db, CurrentAgency current, ConflictService conflicts, CancellationToken ct)
    {
        var (reservation, line, to) = await ReadLateAsync(id, request.To, db, current.Value, ct);
        var from = line.EndsAt < to ? line.EndsAt : reservation.EndsAt;
        return TypedResults.Ok(await conflicts.PreviewAsync(current.Value, reservation.VehicleId, from, to, id, ct));
    }

    /// <summary>The customer will be late: their line of the calendar grows, and the next customers get another car.</summary>
    private static async Task<NoContent> DeclareLateness(
        Guid id, LatenessRequest request, FleetlyDb db, CurrentAgency current, ConflictService conflicts, AuditLog audit, CancellationToken ct)
    {
        var (reservation, line, to) = await ReadLateAsync(id, request.ExpectedReturn, db, current.Value, ct);
        if (to > line.EndsAt)
        {
            await conflicts.ResolveAsync(current.Value, reservation.VehicleId, line.EndsAt, to, id, request.Resolutions, "late", () =>
            {
                line.EndsAt = to;
                audit.Write("reservation.late", reservation.Code, ("expected", request.ExpectedReturn.ToString("O", null)));
            }, ct);
        }

        return TypedResults.NoContent();
    }

    // ------------------------------------------------------------ workshop and damage

    private static async Task<Ok<ImpactPreview>> PreviewBlock(
        Guid id, ImpactRequest request, FleetlyDb db, CurrentAgency current, ConflictService conflicts, TimeProvider clock, CancellationToken ct)
    {
        EnsureBlockPeriod(request.From, request.To, clock.GetUtcNow());
        if (!await db.Vehicles.AnyAsync(row => row.Id == id && row.Status == VehicleStatus.Active, ct))
        {
            throw ApiException.NotFound("vehicle");
        }

        return TypedResults.Ok(await conflicts.PreviewAsync(current.Value, id, request.From, request.To, null, ct));
    }

    private static async Task<NoContent> Block(
        Guid id, BlockRequest request, FleetlyDb db, TenantSession session, CurrentAgency current, ConflictService conflicts, AuditLog audit,
        TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        EnsureBlockPeriod(request.From, request.To, now);
        if (request.Kind == BookingKind.Rental)
        {
            throw ApiException.Invalid("INVALID_VALUE", "A block is for the workshop or a damage.");
        }

        var vehicle = await db.Vehicles.SingleOrDefaultAsync(row => row.Id == id && row.Status == VehicleStatus.Active, ct)
            ?? throw ApiException.NotFound("vehicle");
        var damage = request.DamageCaseId is { } caseId
            ? await db.DamageCases.AsTracking().SingleOrDefaultAsync(row => row.Id == caseId && row.VehicleId == id, ct) ?? throw ApiException.NotFound("damage case")
            : null;
        await CutFinishedRentalsAsync(db, id, request.From, request.To, ct);
        await conflicts.ResolveAsync(current.Value, id, request.From, request.To, null, request.Resolutions, "workshop", () =>
        {
            var block = new VehicleBooking
            {
                AgencyId = session.AgencyId,
                VehicleId = id,
                Kind = request.Kind,
                StartsAt = request.From,
                EndsAt = request.To,
                Title = request.Title.Trim(),
                CreatedAt = now,
            };
            db.Bookings.Add(block);
            if (damage is not null)
            {
                damage.StartRepair();
                damage.BookingId = block.Id;
            }

            audit.Write("vehicle.blocked", $"{vehicle.Name} {vehicle.Plate}", ("title", request.Title.Trim()));
        }, ct);
        return TypedResults.NoContent();
    }

    /// <summary>The preparation after a finished rental gives way: the car goes straight to the workshop.</summary>
    private static async Task CutFinishedRentalsAsync(FleetlyDb db, Guid vehicleId, DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        var tails = await (from line in db.Bookings.AsTracking()
                           where line.VehicleId == vehicleId && line.ReleasedAt == null && line.StartsAt < end && line.EndsAt > start
                           join reservation in db.Reservations on line.ReservationId equals (Guid?)reservation.Id
                           where reservation.Status == ReservationStatus.Completed || reservation.VehicleId != vehicleId
                           select line).ToListAsync(ct);
        foreach (var line in tails)
        {
            line.EndsAt = start > line.StartsAt ? start : line.StartsAt.AddMinutes(1);
        }

        await db.SaveChangesAsync(ct);
    }

    private static void EnsureBlockPeriod(DateTimeOffset from, DateTimeOffset to, DateTimeOffset now)
    {
        if (to <= from || to > from.AddDays(180) || to <= now)
        {
            throw ApiException.Invalid("INVALID_PERIOD", "The end must be after the beginning and in the future.");
        }
    }

    private static async Task<VehicleBooking> FindBlockAsync(Guid id, FleetlyDb db, CancellationToken ct) =>
        await db.Bookings.AsTracking().SingleOrDefaultAsync(row => row.Id == id && row.Kind != BookingKind.Rental && row.ReleasedAt == null, ct)
        ?? throw ApiException.NotFound("block");

    private static async Task<NoContent> MoveBlockEnd(
        Guid id, BlockEndRequest request, FleetlyDb db, TenantSession session, LiveUpdates live, TimeProvider clock, CancellationToken ct)
    {
        var block = await FindBlockAsync(id, db, ct);
        EnsureBlockPeriod(block.StartsAt, request.EndsAt, clock.GetUtcNow());
        block.EndsAt = request.EndsAt; // the calendar refuses if the next rental is in the way
        await db.SaveChangesAsync(ct);
        live.CalendarChangedAfterCommit(session);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> ReleaseBlock(
        Guid id, FleetlyDb db, TenantSession session, LiveUpdates live, AuditLog audit, TimeProvider clock, CancellationToken ct)
    {
        Release(await FindBlockAsync(id, db, ct), clock.GetUtcNow());
        audit.Write("vehicle.released", id.ToString());
        await db.SaveChangesAsync(ct);
        live.CalendarChangedAfterCommit(session);
        return TypedResults.NoContent();
    }

    /// <summary>Finished early: the days already spent stay in the calendar. Not started: the line disappears.</summary>
    public static void Release(VehicleBooking block, DateTimeOffset now)
    {
        if (block.StartsAt < now && block.EndsAt > now)
        {
            block.EndsAt = now;
        }
        else if (block.StartsAt >= now)
        {
            block.ReleasedAt = now;
        }
    }
}

/// <summary>The place of a list: "ticks.id".</summary>
internal static class Cursor
{
    public static string Write(DateTimeOffset at, Guid id) => $"{at.UtcTicks}.{id:N}";

    public static (DateTimeOffset? At, Guid Id) Read(string? cursor) =>
        cursor?.Split('.') is [{ } ticks, { } id] && long.TryParse(ticks, out var value) && value is >= 0 and < 3_155_378_975_999_999_999
        && Guid.TryParseExact(id, "N", out var parsed) ? (new DateTimeOffset(value, TimeSpan.Zero), parsed) : (null, Guid.Empty);
}
