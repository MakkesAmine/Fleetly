using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Fleetly.Api.Modules.Messages;
using Fleetly.Api.Modules.Office;
using Fleetly.Api.Modules.Payments;
using Fleetly.Api.Modules.Tracking;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Booking;
using Fleetly.Domain.Money;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Rental;

public sealed record CustomerProfile(
    string FullName, string Email, string Phone, string Address, string City, DateOnly? BirthDate, string? LicenseNumber, DateOnly? LicenseIssuedOn,
    bool AcceptsWhatsapp);

public sealed record ReservationCar(
    string Name, VehicleBody Body, string Paint, string? PhotoKey, int? ModelYear, FuelType Fuel, Gearbox Gearbox, int Seats, string ClassName, string? Plate);

public sealed record CustomerReservation(
    Guid Id, string Code, ReservationStatus Status, DateTimeOffset StartsAt, DateTimeOffset EndsAt, long TotalMillimes,
    DateTimeOffset? ExpiresAt, ReservationCar Car);

public sealed record DocumentLink(string Kind, string Number, DateTimeOffset IssuedAt, long? TotalMillimes, Guid FileId, string Sha256);

public sealed record MessageDto(CustomerMessageKind Kind, IReadOnlyDictionary<string, string> Details, DateTimeOffset At);

public sealed record DepositDto(DepositStatus Status, long AmountMillimes, long KeptMillimes, string? Reason);

/// <summary>What the customer paid and got back. Typing mistakes and their corrections stay between colleagues.</summary>
public sealed record CustomerPayment(PaymentDirection Direction, PaymentMethod Method, long AmountMillimes, DateTimeOffset At);

/// <summary>What is left to do for the money. The bank account is given only while it is useful.</summary>
public sealed record PaymentTermsDto(
    PaymentPlan Plan, PaymentWay Way, long AdvanceMillimes, AccountDto Account, BankDto? Bank, string? TransferReference, DateTimeOffset? TransferDeclaredAt);

public sealed record TransferRequest([Required, StringLength(60, MinimumLength = 2)] string Reference);

public sealed record CustomerReservationDetail(
    CustomerReservation Reservation, PriceQuote Quote, long DepositMillimes, DepositDto? Deposit, long? RefundIfCancelledMillimes,
    PaymentTermsDto Payment, IReadOnlyList<CustomerPayment> Payments, IReadOnlyList<DocumentLink> Documents, IReadOnlyList<MessageDto> Messages);

internal static class CustomerEndpoints
{
    public static void MapCustomers(this IEndpointRouteBuilder api)
    {
        var mine = api.MapGroup("/agencies/{agency}/me").WithTags("Customer").RequireAntiforgeryToken().ForCustomers();
        mine.MapGet("/profile", GetProfile);
        mine.MapPost("/reservations", Book).RequireRateLimiting(RateLimits.Booking);
        mine.MapGet("/reservations", List);
        mine.MapGet("/reservations/{id:guid}", Get);
        mine.MapGet("/reservations/{id:guid}/contract", ContractEndpoints.PrintMine);
        mine.MapPost("/reservations/{id:guid}/cancellation", Cancel);
        mine.MapPost("/reservations/{id:guid}/transfer", DeclareTransfer).RequireRateLimiting(RateLimits.Booking);
        mine.MapGet("/files/{id:guid}", Download);
    }

    private static async Task<Ok<CustomerProfile>> GetProfile(ClaimsPrincipal user, FleetlyDb db, CancellationToken ct)
    {
        var id = user.UserId();
        var customer = await db.Customers.SingleOrDefaultAsync(row => row.UserId == id, ct);
        return TypedResults.Ok(customer is null
            ? new CustomerProfile(user.DisplayName(), user.FindFirstValue(ClaimTypes.Email) ?? "", "", "", "", null, null, null, false)
            : new CustomerProfile(customer.FullName, customer.Email, customer.Phone, customer.Address, customer.City,
                customer.BirthDate, customer.LicenseNumber, customer.LicenseIssuedOn, customer.WhatsappAgreedAt != null));
    }

    private static async Task<Ok<BookingCreated>> Book(
        [FromHeader(Name = "Idempotency-Key")] Guid idempotencyKey, BookingRequest request, ClaimsPrincipal user,
        CurrentAgency current, BookingService bookings, CancellationToken ct) =>
        TypedResults.Ok(await bookings.BookOnlineAsync(current.Value, user.UserId(), idempotencyKey, request, ct));

    private static async Task<Ok<List<CustomerReservation>>> List(TenantSession session, FleetlyDb db, CancellationToken ct) =>
        TypedResults.Ok(await Mine(session, db, null).ToListAsync(ct));

    /// <summary>The filter on the customer is written here, and PostgreSQL applies the same rule underneath.</summary>
    private static IQueryable<CustomerReservation> Mine(TenantSession session, FleetlyDb db, Guid? id) =>
        from reservation in db.Reservations
        where reservation.CustomerId == session.CustomerId && (id == null || reservation.Id == id)
        join vehicle in db.Vehicles on reservation.VehicleId equals vehicle.Id
        join vehicleClass in db.Classes on vehicle.ClassId equals vehicleClass.Id
        orderby reservation.StartsAt descending
        select new CustomerReservation(reservation.Id, reservation.Code, reservation.Status, reservation.StartsAt, reservation.EndsAt,
            reservation.TotalMillimes, reservation.ExpiresAt, new ReservationCar(vehicle.Name, vehicle.Body, vehicle.Paint, vehicle.PhotoKey, vehicle.ModelYear, vehicle.Fuel,
                vehicle.Gearbox, vehicle.Seats, vehicleClass.Name,
                // The plate is only useful once the car is in the customer's hands.
                reservation.Status == ReservationStatus.InProgress || reservation.Status == ReservationStatus.Completed ? vehicle.Plate : null));

    private static async Task<Ok<CustomerReservationDetail>> Get(
        Guid id, TenantSession session, FleetlyDb db, CurrentAgency current, TimeProvider clock, CancellationToken ct)
    {
        var summary = await Mine(session, db, id).SingleOrDefaultAsync(ct) ?? throw ApiException.NotFound("reservation");
        var row = await db.Reservations.SingleAsync(row => row.Id == id, ct);
        var deposit = await db.Deposits.Where(deposit => deposit.ReservationId == id)
            .Select(deposit => new DepositDto(deposit.Status, deposit.AmountMillimes, deposit.KeptMillimes, deposit.Reason)).SingleOrDefaultAsync(ct);
        var account = await db.AccountAsync(id, ct);
        long? refund = row.Status switch
        {
            ReservationStatus.PendingPayment => account.ReceivedMillimes,
            ReservationStatus.Confirmed => Math.Max(0, account.ReceivedMillimes - account.DueMillimes + CancellationPolicy.Refund(
                row.Quote, row.StartsAt, clock.GetUtcNow(), ReservationService.Terms(current.Value), account.ReceivedMillimes).TotalMillimes),
            _ => null,
        };
        return TypedResults.Ok(new CustomerReservationDetail(summary, row.Quote, row.DepositMillimes, deposit, refund,
            new PaymentTermsDto(row.PaymentPlan, row.PaymentWay, row.AdvanceMillimes, account.ToDto(),
                row.Status == ReservationStatus.PendingPayment ? await db.BankAsync(ct) : null, row.TransferReference, row.TransferDeclaredAt),
            await db.Payments.Where(payment => payment.ReservationId == id && payment.CorrectsId == null
                    && !db.Payments.Any(other => other.CorrectsId == payment.Id)).OrderBy(payment => payment.RecordedAt)
                .Select(payment => new CustomerPayment(payment.Direction, payment.Method, payment.AmountMillimes, payment.RecordedAt)).ToListAsync(ct),
            await db.DocumentLinksAsync(id, ct),
            await db.Messages.Where(message => message.ReservationId == id).OrderByDescending(message => message.CreatedAt)
                .Select(message => new MessageDto(message.Kind, message.Details, message.CreatedAt)).ToListAsync(ct)));
    }

    private static async Task<Ok<long>> Cancel(
        Guid id, TenantSession session, FleetlyDb db, ReservationService reservations, CurrentAgency current, CancellationToken ct)
    {
        await EnsureMineAsync(id, session, db, ct);
        await session.ActForAgencyAsync(ct);
        var reservation = await reservations.LockAsync(id, ct);
        var refund = await reservations.CancelAsync(current.Value, reservation, "customer", byAgency: false, ct);
        return TypedResults.Ok(refund);
    }

    /// <summary>
    /// "I made the transfer". Nothing is confirmed by it: the agency looks at its account first. The car waits a
    /// little longer, the time a bank takes.
    /// </summary>
    private static async Task<NoContent> DeclareTransfer(
        Guid id, TransferRequest request, TenantSession session, FleetlyDb db, ReservationService reservations, CurrentAgency current,
        Outbox outbox, LiveUpdates live, TimeProvider clock, CancellationToken ct)
    {
        await EnsureMineAsync(id, session, db, ct);
        if (!current.Value.AcceptsTransfer)
        {
            throw ApiException.Conflict("TRANSFER_UNAVAILABLE", "This agency does not take bank transfers.");
        }

        await session.ActForAgencyAsync(ct);
        var reservation = await reservations.LockAsync(id, ct);
        var first = reservation.TransferDeclaredAt is null;
        reservation.DeclareTransfer(request.Reference.Trim(), clock.GetUtcNow(), ReservationService.Latest(current.Value, reservation));
        if (first)
        {
            outbox.ToAgency(OutgoingKind.TransferDeclared, reservation);
        }

        await db.SaveChangesAsync(ct);
        live.CalendarChangedAfterCommit(session);
        return TypedResults.NoContent();
    }

    private static async Task<FileContentHttpResult> Download(Guid id, FleetlyDb db, CancellationToken ct)
    {
        // Contracts, amendments and invoices only: photos and signatures stay with the agency.
        var file = await db.Files.SingleOrDefaultAsync(row => row.Id == id && row.ContentType == "application/pdf", ct)
            ?? throw ApiException.NotFound("file");
        return TypedResults.File(file.Bytes, file.ContentType);
    }

    private static async Task EnsureMineAsync(Guid id, TenantSession session, FleetlyDb db, CancellationToken ct)
    {
        if (session.CustomerId is null || !await db.Reservations.AnyAsync(row => row.Id == id && row.CustomerId == session.CustomerId, ct))
        {
            throw ApiException.NotFound("reservation");
        }
    }

    public static async Task<IReadOnlyList<DocumentLink>> DocumentLinksAsync(this FleetlyDb db, Guid reservationId, CancellationToken ct)
    {
        var contracts = await (from contract in db.Contracts
                               where contract.ReservationId == reservationId && contract.PdfFileId != null
                               join file in db.Files on contract.PdfFileId equals file.Id
                               select new DocumentLink("Contract", contract.Number!, contract.SignedAt!.Value, null, file.Id, file.Sha256)).ToListAsync(ct);
        var amendments = await (from contract in db.Contracts
                                where contract.ReservationId == reservationId
                                join amendment in db.Amendments on contract.Id equals amendment.ContractId
                                join file in db.Files on amendment.PdfFileId equals file.Id
                                orderby amendment.Sequence
                                select new DocumentLink("Amendment", contract.Number + "/" + amendment.Sequence, amendment.SignedAt, null, file.Id, file.Sha256))
            .ToListAsync(ct);
        var invoices = await (from invoice in db.Invoices
                              where invoice.ReservationId == reservationId
                              join file in db.Files on invoice.PdfFileId equals file.Id
                              orderby invoice.IssuedAt
                              select new DocumentLink(invoice.Kind == InvoiceKind.CreditNote ? "CreditNote" : "Invoice",
                                  invoice.Number, invoice.IssuedAt, invoice.TotalMillimes, file.Id, file.Sha256)).ToListAsync(ct);
        return [.. contracts, .. amendments, .. invoices];
    }
}
