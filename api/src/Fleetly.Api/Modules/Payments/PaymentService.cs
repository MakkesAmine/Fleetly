using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Fleetly.Api.Modules.Office;
using Fleetly.Api.Modules.Rental;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Booking;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Payments;

/// <summary>Money that changed hands at the agency or arrived at its bank. Fleetly records it; it never moves any.</summary>
public sealed record PaymentInput(
    [Range(1, 1_000_000_000)] long AmountMillimes, PaymentMethod Method, [StringLength(60)] string Reference = "");

internal sealed class PaymentService(
    FleetlyDb db, TenantSession session, ReservationService reservations, AuditLog audit, TimeProvider clock)
{
    /// <summary>
    /// Records money received. Once the advance is covered, the reservation is confirmed. Money that comes too late is
    /// recorded as well, because it is there: the car is taken back if it is still free, otherwise the amount waits to
    /// be refunded.
    /// </summary>
    public async Task ReceiveAsync(Agency agency, Guid reservationId, PaymentInput input, Guid key, CancellationToken ct)
    {
        var reservation = await OpenAsync(reservationId, ct);
        if (await IsKnownAsync(reservationId, input, key, ct))
        {
            return;
        }

        var account = await db.AccountAsync(reservationId, ct);
        var before = reservation.Status;
        var running = before is ReservationStatus.Confirmed or ReservationStatus.InProgress or ReservationStatus.Completed;
        EnsureAtMost(input.AmountMillimes, running ? account.BalanceMillimes : reservation.TotalMillimes - account.ReceivedMillimes);
        Add(reservation, PaymentDirection.In, input, key);
        audit.Write("payment.received", reservation.Code, Details(input));
        await db.SaveChangesAsync(ct);

        var enough = account.ReceivedMillimes + input.AmountMillimes >= reservation.AdvanceMillimes;
        if (before == ReservationStatus.PendingPayment && enough)
        {
            await reservations.ConfirmAsync(agency, reservation, ct);
        }
        else if (before == ReservationStatus.PendingPayment)
        {
            reservation.KeepUntil(ReservationService.Latest(agency, reservation));
            Tell(reservation, CustomerMessageKind.PaymentReceived, input);
        }
        else if (before == ReservationStatus.Expired && enough && await reservations.TakeBackAsync(agency, reservation, ct))
        {
            await reservations.ConfirmAsync(agency, reservation, ct);
        }
        else
        {
            Tell(reservation, running ? CustomerMessageKind.PaymentReceived : CustomerMessageKind.PaidTooLate, input);
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>The employee trusts the customer, or the bank kept a fee: the reservation is firm without the full advance.</summary>
    public async Task ConfirmAnywayAsync(Agency agency, Guid reservationId, CancellationToken ct)
    {
        var reservation = await OpenAsync(reservationId, ct);
        audit.Write("reservation.confirmed", reservation.Code);
        await reservations.ConfirmAsync(agency, reservation, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task RefundAsync(Guid reservationId, PaymentInput input, Guid key, CancellationToken ct)
    {
        var reservation = await OpenAsync(reservationId, ct);
        if (await IsKnownAsync(reservationId, input, key, ct))
        {
            return;
        }

        EnsureAtMost(input.AmountMillimes, -(await db.AccountAsync(reservationId, ct)).BalanceMillimes);
        Add(reservation, PaymentDirection.Out, input, key);
        audit.Write("payment.refunded", reservation.Code, Details(input));
        Tell(reservation, CustomerMessageKind.Refunded, input);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>A line typed by mistake stays in the register, with the opposite line beside it.</summary>
    public async Task<Guid> CorrectAsync(Guid paymentId, string reason, CancellationToken ct)
    {
        var payment = await db.Payments.SingleOrDefaultAsync(row => row.Id == paymentId, ct) ?? throw ApiException.NotFound("payment");
        var reservation = await OpenAsync(payment.ReservationId, ct);
        if (payment.CorrectsId is not null || await db.Payments.AnyAsync(row => row.CorrectsId == paymentId, ct))
        {
            throw ApiException.Conflict("PAYMENT_CORRECTED", "This payment is already corrected.");
        }

        var input = new PaymentInput(payment.AmountMillimes, payment.Method, payment.Reference);
        Add(reservation, payment.Direction == PaymentDirection.In ? PaymentDirection.Out : PaymentDirection.In, input, Guid.CreateVersion7(), reason, paymentId);
        audit.Write("payment.corrected", reservation.Code, [.. Details(input), ("reason", reason)]);
        await db.SaveChangesAsync(ct);
        return reservation.Id;
    }

    /// <summary>Money taken during a step that is already locked: keys handed over, extension, return.</summary>
    public async Task TakeAsync(Reservation reservation, PaymentInput? input, long atMost, CancellationToken ct)
    {
        if (input is null)
        {
            return;
        }

        EnsureAtMost(input.AmountMillimes, atMost);
        Add(reservation, PaymentDirection.In, input, Guid.CreateVersion7());
        audit.Write("payment.received", reservation.Code, Details(input));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The car first, then the reservation: the same order as everywhere else.</summary>
    private async Task<Reservation> OpenAsync(Guid id, CancellationToken ct)
    {
        var vehicle = await db.Reservations.Where(row => row.Id == id).Select(row => (Guid?)row.VehicleId).SingleOrDefaultAsync(ct)
            ?? throw ApiException.NotFound("reservation");
        await reservations.LockVehiclesAsync([vehicle], ct);
        return await reservations.LockAsync(id, ct);
    }

    /// <summary>The same click sent twice is one payment.</summary>
    private async Task<bool> IsKnownAsync(Guid reservationId, PaymentInput input, Guid key, CancellationToken ct)
    {
        var known = await db.Payments.SingleOrDefaultAsync(row => row.IdempotencyKey == key, ct);
        return known is not null && (known.ReservationId == reservationId && known.AmountMillimes == input.AmountMillimes
            ? true
            : throw ApiException.Invalid("IDEMPOTENCY_REUSED", "This key was already used for another payment."));
    }

    private static void EnsureAtMost(long amount, long limit)
    {
        if (limit <= 0)
        {
            throw ApiException.Conflict("NOTHING_TO_PAY", "There is nothing left to settle on this reservation.");
        }

        if (amount > limit)
        {
            throw ApiException.Conflict("AMOUNT_TOO_HIGH", "This is more than what is left.",
                new Dictionary<string, object?> { ["maximumMillimes"] = limit });
        }
    }

    private void Add(Reservation reservation, PaymentDirection direction, PaymentInput input, Guid key, string note = "", Guid? corrects = null) =>
        db.Payments.Add(new Payment
        {
            AgencyId = reservation.AgencyId,
            ReservationId = reservation.Id,
            Direction = direction,
            Method = input.Method,
            AmountMillimes = input.AmountMillimes,
            Reference = input.Reference.Trim(),
            Note = note,
            CorrectsId = corrects,
            IdempotencyKey = key,
            RecordedBy = session.UserId,
            RecordedAt = clock.GetUtcNow(),
        });

    private void Tell(Reservation reservation, CustomerMessageKind kind, PaymentInput input) =>
        reservations.Tell(reservation, kind, ("amount", Text(input.AmountMillimes)), ("method", input.Method.ToString()));

    private static (string, string)[] Details(PaymentInput input) => input.Reference.Trim() is { Length: > 0 } reference
        ? [("amount", Text(input.AmountMillimes)), ("method", input.Method.ToString()), ("reference", reference)]
        : [("amount", Text(input.AmountMillimes)), ("method", input.Method.ToString())];

    private static string Text(long millimes) => millimes.ToString(CultureInfo.InvariantCulture);
}

internal static class Accounts
{
    /// <summary>Read after the reservation is locked, so that two payments never count on the same balance.</summary>
    public static Task<ReservationAccount> AccountAsync(this FleetlyDb db, Guid reservationId, CancellationToken ct) =>
        db.Accounts.SingleAsync(row => row.ReservationId == reservationId, ct);
}
