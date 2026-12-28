using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Fleetly.Api.Modules.Office;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Booking;
using Fleetly.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Payments;

/// <summary>CorrectsId and Corrected tie a mistake to the line that cancels it.</summary>
public sealed record PaymentDto(
    Guid Id, PaymentDirection Direction, PaymentMethod Method, long AmountMillimes, string Reference, string Note, DateTimeOffset At,
    string? RecordedBy, Guid? CorrectsId, bool Corrected);

/// <summary>Above zero, the balance is still to receive. Below, it is to give back.</summary>
public sealed record AccountDto(long DueMillimes, long ReceivedMillimes, long BalanceMillimes);

public sealed record CorrectionRequest([Required, StringLength(300, MinimumLength = 3)] string Reason);

public sealed record PaymentRow(
    Guid Id, PaymentDirection Direction, PaymentMethod Method, long AmountMillimes, string Reference, string Note, DateTimeOffset At,
    Guid ReservationId, string ReservationCode, string CustomerName, bool Corrected);

public sealed record MethodTotal(PaymentMethod Method, long ReceivedMillimes, long RefundedMillimes);

/// <summary>A reservation with money to receive or to give back. Before the confirmation, the amount is what is missing in the advance.</summary>
public sealed record OpenAccount(
    Guid ReservationId, string Code, ReservationStatus Status, string CustomerName, string CustomerPhone, string VehicleName, string Plate,
    DateTimeOffset StartsAt, long AmountMillimes, DateTimeOffset? ExpiresAt, string? TransferReference, DateTimeOffset? TransferDeclaredAt);

public sealed record PaymentMonth(
    string Month, IReadOnlyList<PaymentRow> Items, IReadOnlyList<MethodTotal> Totals,
    IReadOnlyList<OpenAccount> ToReceive, IReadOnlyList<OpenAccount> ToRefund);

internal static class PaymentEndpoints
{
    public static void MapPayments(this IEndpointRouteBuilder office)
    {
        office.MapGet("/payments", List);
        office.MapPost("/payments/{id:guid}/correction", Correct);
        office.MapPost("/reservations/{id:guid}/payments", Receive);
        office.MapPost("/reservations/{id:guid}/refunds", Refund);
        office.MapPost("/reservations/{id:guid}/confirmation", Confirm);
    }

    private static async Task<Ok<OfficeReservationDetail>> Receive(
        Guid id, [FromHeader(Name = "Idempotency-Key")] Guid key, PaymentInput request, PaymentService payments, FleetlyDb db,
        CurrentAgency current, TimeProvider clock, CancellationToken ct)
    {
        await payments.ReceiveAsync(current.Value, id, request, key, ct);
        return TypedResults.Ok(await CalendarEndpoints.DetailAsync(id, db, clock, ct));
    }

    private static async Task<Ok<OfficeReservationDetail>> Refund(
        Guid id, [FromHeader(Name = "Idempotency-Key")] Guid key, PaymentInput request, PaymentService payments, FleetlyDb db,
        TimeProvider clock, CancellationToken ct)
    {
        await payments.RefundAsync(id, request, key, ct);
        return TypedResults.Ok(await CalendarEndpoints.DetailAsync(id, db, clock, ct));
    }

    private static async Task<Ok<OfficeReservationDetail>> Confirm(
        Guid id, PaymentService payments, FleetlyDb db, CurrentAgency current, TimeProvider clock, CancellationToken ct)
    {
        await payments.ConfirmAnywayAsync(current.Value, id, ct);
        return TypedResults.Ok(await CalendarEndpoints.DetailAsync(id, db, clock, ct));
    }

    private static async Task<Ok<OfficeReservationDetail>> Correct(
        Guid id, CorrectionRequest request, PaymentService payments, FleetlyDb db, TimeProvider clock, CancellationToken ct) =>
        TypedResults.Ok(await CalendarEndpoints.DetailAsync(await payments.CorrectAsync(id, request.Reason.Trim(), ct), db, clock, ct));

    private static async Task<Ok<PaymentMonth>> List(string? month, FleetlyDb db, CurrentAgency current, TimeProvider clock, CancellationToken ct)
    {
        var (from, to, first) = MoneyEndpoints.Month(current.Value, month, clock.GetUtcNow());
        var items = await (from payment in db.Payments
                           where payment.RecordedAt >= @from && payment.RecordedAt < to
                           join reservation in db.Reservations on payment.ReservationId equals reservation.Id
                           join customer in db.Customers on reservation.CustomerId equals customer.Id
                           orderby payment.RecordedAt descending, payment.Id descending
                           select new PaymentRow(payment.Id, payment.Direction, payment.Method, payment.AmountMillimes, payment.Reference, payment.Note,
                               payment.RecordedAt, reservation.Id, reservation.Code, customer.FullName,
                               payment.CorrectsId != null || db.Payments.Any(other => other.CorrectsId == payment.Id))).ToListAsync(ct);
        var open = await (from account in db.Accounts
                          where account.DueMillimes != account.ReceivedMillimes
                          join reservation in db.Reservations on account.ReservationId equals reservation.Id
                          join customer in db.Customers on reservation.CustomerId equals customer.Id
                          join vehicle in db.Vehicles on reservation.VehicleId equals vehicle.Id
                          orderby reservation.StartsAt
                          select new
                          {
                              Reservation = reservation,
                              Balance = account.DueMillimes - account.ReceivedMillimes,
                              account.ReceivedMillimes,
                              customer.FullName,
                              customer.Phone,
                              vehicle.Name,
                              vehicle.Plate,
                          }).ToListAsync(ct);

        // A mistake and its correction cancel each other: they stay in the list, not in the totals.
        var totals = items.Where(row => !row.Corrected).GroupBy(row => row.Method).OrderBy(group => group.Key)
            .Select(group => new MethodTotal(group.Key,
                group.Where(row => row.Direction == PaymentDirection.In).Sum(row => row.AmountMillimes),
                group.Where(row => row.Direction == PaymentDirection.Out).Sum(row => row.AmountMillimes)));
        var accounts = open.ConvertAll(row => new OpenAccount(row.Reservation.Id, row.Reservation.Code, row.Reservation.Status, row.FullName, row.Phone,
            row.Name, row.Plate, row.Reservation.StartsAt,
            row.Reservation.Status == ReservationStatus.PendingPayment ? row.Reservation.AdvanceMillimes - row.ReceivedMillimes : Math.Abs(row.Balance),
            row.Reservation.Status == ReservationStatus.PendingPayment ? row.Reservation.ExpiresAt : null,
            row.Reservation.TransferReference, row.Reservation.TransferDeclaredAt));
        var refunds = open.Where(row => row.Balance < 0).Select(row => row.Reservation.Id).ToHashSet();
        return TypedResults.Ok(new PaymentMonth(first.ToString("yyyy-MM", CultureInfo.InvariantCulture), items, [.. totals],
            [.. accounts.Where(row => !refunds.Contains(row.ReservationId))
                // A transfer to look up in the bank account comes first, then the closest departures.
                .OrderBy(row => row.Status == ReservationStatus.PendingPayment && row.TransferDeclaredAt is not null ? 0 : 1).ThenBy(row => row.StartsAt)],
            [.. accounts.Where(row => refunds.Contains(row.ReservationId))]));
    }

    public static AccountDto ToDto(this ReservationAccount account) => new(account.DueMillimes, account.ReceivedMillimes, account.BalanceMillimes);

    /// <summary>The lines of one reservation, oldest first, with the name of the colleague who wrote them.</summary>
    public static Task<List<PaymentDto>> PaymentsOfAsync(this FleetlyDb db, Guid reservationId, CancellationToken ct) =>
        (from payment in db.Payments
         where payment.ReservationId == reservationId
         join member in db.Members on payment.RecordedBy equals (Guid?)member.UserId into found
         from member in found.DefaultIfEmpty()
         orderby payment.RecordedAt, payment.Id
         select new PaymentDto(payment.Id, payment.Direction, payment.Method, payment.AmountMillimes, payment.Reference, payment.Note, payment.RecordedAt,
             member == null ? null : member.DisplayName, payment.CorrectsId, db.Payments.Any(other => other.CorrectsId == payment.Id))).ToListAsync(ct);
}
