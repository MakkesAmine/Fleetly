using System.Globalization;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Booking;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Messages;

/// <summary>
/// The day before the departure, the day before the return, when a car is late, and before a request expires. Written
/// once per date, whatever the number of servers. Never at night, and never about a date already far behind: after a
/// stop of the server, nobody receives old news.
/// </summary>
internal sealed class CustomerReminders(FleetlyDb db, TenantSession session, Outbox outbox, TimeProvider clock)
{
    private static readonly TimeOnly Morning = new(8, 0);
    private static readonly TimeOnly Evening = new(20, 0);

    public async Task RemindAsync(CancellationToken ct)
    {
        if (!outbox.IsOpen)
        {
            return;
        }

        var now = clock.GetUtcNow();
        foreach (var agency in await db.Agencies.ToListAsync(ct))
        {
            var local = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, agency.Zone()).DateTime);
            if (local < Morning || local >= Evening)
            {
                continue;
            }

            await session.OpenSystemAsync(agency.Id, ct);
            await RemindAsync(agency, now, ct);
            await db.SaveChangesAsync(ct);
            await session.CommitAsync(ct);
            db.ChangeTracker.Clear();
        }
    }

    private async Task RemindAsync(Agency agency, DateTimeOffset now, CancellationToken ct)
    {
        var (soon, tomorrow, yesterday) = (now.AddHours(1), now.AddHours(24), now.AddHours(-24));
        var (lastHours, thisMorning, late) = (now.AddHours(16), now.AddHours(-12), now.AddMinutes(-agency.LateToleranceMinutes));

        foreach (var row in await db.Reservations.Where(row => row.Status == ReservationStatus.PendingPayment && row.TransferDeclaredAt == null
                     && row.ExpiresAt > soon && row.ExpiresAt <= lastHours && row.CreatedAt < thisMorning).ToListAsync(ct))
        {
            await TellOnceAsync(row, CustomerMessageKind.PaymentReminder, row.ExpiresAt!.Value, now, ct);
        }

        foreach (var row in await db.Reservations.Where(row => row.Status == ReservationStatus.Confirmed
                     && row.StartsAt > soon && row.StartsAt <= tomorrow && row.ConfirmedAt < thisMorning).ToListAsync(ct))
        {
            await TellOnceAsync(row, CustomerMessageKind.PickupReminder, row.StartsAt, now, ct);
        }

        foreach (var row in await db.Reservations.Where(row => row.Status == ReservationStatus.InProgress
                     && row.EndsAt > soon && row.EndsAt <= tomorrow && row.StartsAt < yesterday).ToListAsync(ct))
        {
            await TellOnceAsync(row, CustomerMessageKind.ReturnReminder, row.EndsAt, now, ct);
        }

        foreach (var row in await db.Reservations.Where(row => row.Status == ReservationStatus.InProgress
                     && row.EndsAt < late && row.EndsAt > yesterday).ToListAsync(ct))
        {
            await TellOnceAsync(row, CustomerMessageKind.Late, row.EndsAt, now, ct);
        }
    }

    private async Task TellOnceAsync(Reservation reservation, CustomerMessageKind kind, DateTimeOffset about, DateTimeOffset now, CancellationToken ct)
    {
        var (id, name, occasion) = (Guid.CreateVersion7(), kind.ToString(), about.ToString("O", CultureInfo.InvariantCulture));
        var (email, whatsapp) = (outbox.EmailStatus?.ToString(), outbox.WhatsappStatus?.ToString());
        if (await db.Database.ExecuteSqlAsync($"""
                INSERT INTO fleetly.customer_message (agency_id, id, customer_id, reservation_id, kind, details, occasion, email_status, whatsapp_status, created_at)
                VALUES ({reservation.AgencyId}, {id}, {reservation.CustomerId}, {reservation.Id}, {name}, jsonb_build_object(), {occasion}, {email}, {whatsapp}, {now.UtcDateTime})
                ON CONFLICT DO NOTHING
                """, ct) == 1)
        {
            outbox.ToCustomer(reservation.AgencyId, id, kind);
        }
    }
}
