using System.Globalization;
using Fleetly.Api.Modules.Messages;
using Fleetly.Api.Modules.Payments;
using Fleetly.Api.Modules.Tracking;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Booking;
using Fleetly.Domain.Contracts;
using Fleetly.Domain.Money;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Rental;

/// <summary>The steps shared by the storefront, the desk, the payments and the scheduled tasks.</summary>
internal sealed class ReservationService(
    FleetlyDb db, TenantSession session, InvoiceService invoices, Outbox outbox, LiveUpdates live, TimeProvider clock)
{
    /// <summary>Loads and locks a reservation: two actions on the same one follow each other.</summary>
    public async Task<Reservation> LockAsync(Guid id, CancellationToken ct)
    {
        var agencyId = session.AgencyId;
        return await db.Reservations
            .FromSql($"SELECT * FROM fleetly.reservation WHERE agency_id = {agencyId} AND id = {id} FOR UPDATE")
            .AsTracking().SingleOrDefaultAsync(ct) ?? throw ApiException.NotFound("reservation");
    }

    /// <summary>
    /// Everything that writes in the calendar of a car takes its row first, so that rivals queue instead of blocking
    /// each other. Without it PostgreSQL still refuses the overlap, but only after its one-second deadlock check.
    /// Several cars are always locked in the same order.
    /// </summary>
    public async Task<bool> LockVehiclesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var agencyId = session.AgencyId;
        var wanted = ids.Distinct().ToArray();
        var active = await db.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM fleetly.vehicle
            WHERE agency_id = {agencyId} AND id = ANY ({wanted}) AND status = 'Active' ORDER BY id FOR NO KEY UPDATE
            """).ToListAsync(ct);
        return active.Count == wanted.Length;
    }

    public VehicleBooking Block(Agency agency, Reservation reservation) => new()
    {
        AgencyId = agency.Id,
        VehicleId = reservation.VehicleId,
        Kind = BookingKind.Rental,
        StartsAt = reservation.StartsAt,
        EndsAt = reservation.EndsAt.AddMinutes(agency.PreparationMinutes),
        ReservationId = reservation.Id,
        CreatedAt = clock.GetUtcNow(),
    };

    /// <summary>
    /// Frees the cars held by unpaid reservations that are out of time. The scheduled task does it every minute;
    /// a booking does it too for the car it wants, so nobody is refused because of a late task. A reservation that
    /// received money never leaves by itself: the agency decides.
    /// </summary>
    public async Task<int> ExpireUnpaidAsync(Guid? vehicleId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var agencyId = session.AgencyId;
        var expired = await db.Database.SqlQuery<Guid>($"""
            WITH late AS (
              UPDATE fleetly.reservation SET status = 'Expired'
              WHERE agency_id = {agencyId} AND status = 'PendingPayment' AND expires_at <= {now}
                AND NOT EXISTS (SELECT 1 FROM fleetly.payment p WHERE p.agency_id = reservation.agency_id AND p.reservation_id = reservation.id
                  GROUP BY p.reservation_id HAVING sum(CASE p.direction WHEN 'In' THEN p.amount_millimes ELSE -p.amount_millimes END) > 0)
                AND ({vehicleId}::uuid IS NULL OR vehicle_id = {vehicleId})
              RETURNING id),
            freed AS (
              UPDATE fleetly.vehicle_booking b SET released_at = {now}
              FROM late WHERE b.agency_id = {agencyId} AND b.reservation_id = late.id AND b.released_at IS NULL)
            SELECT id AS "Value" FROM late
            """).ToListAsync(ct);
        if (expired.Count > 0)
        {
            foreach (var reservation in await db.Reservations.Where(row => expired.Contains(row.Id)).ToListAsync(ct))
            {
                Tell(reservation, CustomerMessageKind.Expired);
            }

            await db.SaveChangesAsync(ct);
            live.CalendarChangedAfterCommit(session);
        }

        return expired.Count;
    }

    /// <summary>The last moment a car waits for a customer: the departure, and the usual tolerance.</summary>
    public static DateTimeOffset Latest(Agency agency, Reservation reservation) => reservation.StartsAt.AddMinutes(agency.LateToleranceMinutes);

    /// <summary>The advance arrived after the deadline. The reservation comes back only if nobody took the car. The car is already locked.</summary>
    public async Task<bool> TakeBackAsync(Agency agency, Reservation reservation, CancellationToken ct)
    {
        var line = Block(agency, reservation);
        if (Latest(agency, reservation) <= clock.GetUtcNow()
            || !await db.Vehicles.AnyAsync(row => row.Id == line.VehicleId && row.Status == VehicleStatus.Active, ct)
            || await db.Bookings.AnyAsync(row => row.VehicleId == line.VehicleId && row.ReleasedAt == null
                && row.StartsAt < line.EndsAt && row.EndsAt > line.StartsAt, ct))
        {
            return false;
        }

        reservation.TakeBack();
        db.Bookings.Add(line);
        return true;
    }

    /// <summary>Paid: the reservation is firm, the invoice is issued and the contract waits as a draft.</summary>
    public async Task ConfirmAsync(Agency agency, Reservation reservation, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        reservation.Confirm(now);
        var customer = await db.Customers.SingleAsync(row => row.Id == reservation.CustomerId, ct);
        var terms = await db.Terms.OrderByDescending(row => row.Version).Select(row => row.Id).FirstAsync(ct);
        db.Contracts.Add(RentalContract.Draft(agency.Id, reservation.Id, terms, now));
        Tell(reservation, CustomerMessageKind.Confirmed);
        await invoices.IssueRentalAsync(agency, reservation, customer, reservation.Quote, InvoiceKind.Rental, ct);
        live.CalendarChangedAfterCommit(session);
    }

    /// <summary>Cancels and frees the car. Returns the money to give back: the agency then records how it did it.</summary>
    public async Task<long> CancelAsync(
        Agency agency, Reservation reservation, string reason, bool byAgency, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var received = (await db.AccountAsync(reservation.Id, ct)).ReceivedMillimes;
        var refund = reservation.Status == ReservationStatus.Confirmed
            ? CancellationPolicy.Refund(reservation.Quote, reservation.StartsAt, now, Terms(agency), received, agencyFault: byAgency)
            : null;
        reservation.Cancel(now, reason);
        await ReleaseAsync(reservation.Id, ct);
        if (refund is not null)
        {
            var contract = await db.Contracts.AsTracking().SingleAsync(row => row.ReservationId == reservation.Id, ct);
            contract.Void();
            if (refund.TotalMillimes > 0)
            {
                var original = await db.Invoices.SingleAsync(row => row.ReservationId == reservation.Id && row.Kind == InvoiceKind.Rental, ct);
                var customer = await db.Customers.SingleAsync(row => row.Id == reservation.CustomerId, ct);
                await invoices.IssueCreditNoteAsync(agency, reservation, customer, original, refund, reservation.Quote.VatRateBp, ct);
            }
        }

        await db.SaveChangesAsync(ct);
        var back = Math.Max(0, -(await db.AccountAsync(reservation.Id, ct)).BalanceMillimes);
        var amount = ("refund", back.ToString(CultureInfo.InvariantCulture));
        if (byAgency)
        {
            Tell(reservation, CustomerMessageKind.CancelledByAgency, ("reason", reason), amount);
        }
        else
        {
            Tell(reservation, CustomerMessageKind.CancelledByCustomer, amount);
            outbox.ToAgency(OutgoingKind.BookingCancelled, reservation);
        }

        await db.SaveChangesAsync(ct);
        live.CalendarChangedAfterCommit(session);
        return back;
    }

    public async Task ReleaseAsync(Guid reservationId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await db.Bookings.Where(line => line.ReservationId == reservationId && line.ReleasedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(line => line.ReleasedAt, now), ct);
    }

    /// <summary>Shown in the customer's reservation, and sent by e-mail (and WhatsApp when it was agreed).</summary>
    public void Tell(Reservation reservation, CustomerMessageKind kind, params (string Key, string Value)[] details) => Tell(reservation, kind, null, details);

    /// <summary>Link: a secret address, given to the customer and kept nowhere.</summary>
    public void Tell(Reservation reservation, CustomerMessageKind kind, Uri? link, params (string Key, string Value)[] details)
    {
        var message = new CustomerMessage
        {
            AgencyId = reservation.AgencyId,
            CustomerId = reservation.CustomerId,
            ReservationId = reservation.Id,
            Kind = kind,
            Details = details.ToDictionary(detail => detail.Key, detail => detail.Value),
            EmailStatus = outbox.EmailStatus,
            WhatsappStatus = outbox.WhatsappStatus,
            CreatedAt = clock.GetUtcNow(),
        };
        db.Messages.Add(message);
        outbox.ToCustomer(reservation.AgencyId, message.Id, kind, link?.OriginalString);
    }

    public static CancellationTerms Terms(Agency agency) => new(agency.FreeCancellationHours, agency.LateCancellationFeeBp);
}
