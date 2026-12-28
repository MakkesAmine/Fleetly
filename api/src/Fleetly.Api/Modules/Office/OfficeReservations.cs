using Fleetly.Api.Modules.Messages;
using Fleetly.Api.Modules.Payments;
using Fleetly.Api.Modules.Rental;
using Fleetly.Domain;
using Fleetly.Domain.Contracts;
using Fleetly.Domain.Money;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Office;

public sealed record OfficeReservation(
    Guid Id, string Code, ReservationStatus Status, ReservationSource Source, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    Guid CustomerId, string CustomerName, string CustomerPhone, Guid VehicleId, string VehicleName, string Plate,
    VehicleBody Body, string Paint, string? PhotoKey, string ClassName, long TotalMillimes, DateTimeOffset? ExpiresAt,
    PaymentPlan PaymentPlan, PaymentWay PaymentWay, long AdvanceMillimes, long BalanceMillimes, string? TransferReference, DateTimeOffset? TransferDeclaredAt);

public sealed record DriverDto(
    Guid Id, string FullName, DateOnly BirthDate, string LicenseNumber, DateOnly LicenseIssuedOn, bool IsMain, IdentityDocument? Document);

public sealed record MarkDto(Guid Id, DamageKind Kind, CarZone Zone, double X, double Y, DateTimeOffset NotedAt, Guid? PhotoFileId);

public sealed record HandoverDto(HandoverDirection Direction, Guid VehicleId, DateTimeOffset At, int OdometerKm, int FuelEighths, string Note);

public sealed record CustomerCard(
    Guid Id, string FullName, string Email, string Phone, string Address, string City, DateOnly? BirthDate, string? LicenseNumber, DateOnly? LicenseIssuedOn,
    IdentityDocument? Document, bool AcceptsWhatsapp);

public sealed record ContractLinkState(DateTimeOffset ExpiresAt, DateTimeOffset? OpenedAt);

public sealed record ContractDto(
    ContractStatus Status, string? Number, DateTimeOffset? SignedAt, SignatureMethod? SignatureMethod, string? ContentSha256,
    ContractForm Form, bool Filled, ContractLinkState? Link);

public sealed record OfficeReservationDetail(
    OfficeReservation Reservation, CustomerCard Customer, IReadOnlyList<DriverDto> Drivers, PriceQuote Quote, long DepositMillimes,
    DepositDto? Deposit, ContractDto? Contract, int VehicleOdometerKm, int VehicleFuelEighths, DateOnly? PapersValidUntil,
    IReadOnlyList<MarkDto> OpenMarks, IReadOnlyList<HandoverDto> Handovers, AccountDto Account, BankDto? Bank, IReadOnlyList<PaymentDto> Payments,
    IReadOnlyList<DocumentLink> Documents, IReadOnlyList<OfficeMessage> Messages, string Terms, DateTimeOffset? NextDepartureAt);

/// <summary>Text: the same words, ready to be sent by hand. The states say whether the customer was reached.</summary>
public sealed record OfficeMessage(
    Guid Id, CustomerMessageKind Kind, DateTimeOffset At, string Text, MessageStatus? EmailStatus, MessageStatus? WhatsappStatus);

/// <summary>Where the customer sends the transfer.</summary>
public sealed record BankDto(string BankName, string Holder, string Rib, string Iban);

internal static class OfficeReservations
{
    /// <summary>A reservation with its customer and its car, in one query.</summary>
    public static IQueryable<OfficeReservation> OfficeView(
        this FleetlyDb db, System.Linq.Expressions.Expression<Func<Fleetly.Domain.Booking.Reservation, bool>> filter) =>
        from reservation in db.Reservations.Where(filter)
        join customer in db.Customers on reservation.CustomerId equals customer.Id
        join vehicle in db.Vehicles on reservation.VehicleId equals vehicle.Id
        join vehicleClass in db.Classes on vehicle.ClassId equals vehicleClass.Id
        join account in db.Accounts on reservation.Id equals account.ReservationId
        orderby reservation.StartsAt, reservation.Id
        select new OfficeReservation(reservation.Id, reservation.Code, reservation.Status, reservation.Source, reservation.StartsAt,
            reservation.EndsAt, customer.Id, customer.FullName, customer.Phone, vehicle.Id, vehicle.Name, vehicle.Plate, vehicle.Body,
            vehicle.Paint, vehicle.PhotoKey, vehicleClass.Name, reservation.TotalMillimes, reservation.ExpiresAt,
            reservation.PaymentPlan, reservation.PaymentWay, reservation.AdvanceMillimes, account.DueMillimes - account.ReceivedMillimes,
            reservation.TransferReference, reservation.TransferDeclaredAt);

    public static async Task<BankDto?> BankAsync(this FleetlyDb db, CancellationToken ct) =>
        await db.Banks.SingleOrDefaultAsync(ct) is { } bank ? new BankDto(bank.BankName, bank.Holder, bank.Rib, Rib.Iban(bank.Rib)) : null;

    public static async Task<List<OfficeMessage>> MessagesOfAsync(this FleetlyDb db, Guid agencyId, Guid reservationId, CancellationToken ct)
    {
        var messages = await db.Messages.Where(row => row.ReservationId == reservationId).OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).ToListAsync(ct);
        if (messages.Count == 0)
        {
            return [];
        }

        var about = await CustomerCase.LoadAsync(db, agencyId, reservationId, ct);
        return messages.ConvertAll(row => new OfficeMessage(row.Id, row.Kind, row.CreatedAt, about.Sentence(row.Kind, row.Details), row.EmailStatus, row.WhatsappStatus));
    }

    public static Task<List<MarkDto>> OpenMarksAsync(this FleetlyDb db, Guid vehicleId, CancellationToken ct) =>
        db.DamageMarks.Where(mark => mark.VehicleId == vehicleId && mark.RepairedAt == null).OrderBy(mark => mark.NotedAt)
            .Select(mark => new MarkDto(mark.Id, mark.Kind, mark.Zone, mark.X, mark.Y, mark.NotedAt, mark.PhotoFileId)).ToListAsync(ct);
}
