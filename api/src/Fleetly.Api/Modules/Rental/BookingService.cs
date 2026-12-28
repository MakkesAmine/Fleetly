using System.ComponentModel.DataAnnotations;
using Fleetly.Api.Modules.Accounts;
using Fleetly.Api.Modules.Messages;
using Fleetly.Api.Modules.Payments;
using Fleetly.Api.Modules.Storefront;
using Fleetly.Api.Modules.Tracking;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Booking;
using Fleetly.Domain.Money;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Documents;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Rental;

public sealed record DriverInput(
    [Required, StringLength(120, MinimumLength = 1)] string FullName,
    DateOnly BirthDate,
    [Required, StringLength(40, MinimumLength = 1)] string LicenseNumber,
    DateOnly LicenseIssuedOn,
    IdentityInput? Document = null);

/// <summary>A Tunisian identity card has eight digits; a passport or a residence permit is copied as printed.</summary>
public sealed record IdentityInput(IdentityDocumentKind Kind, [Required, StringLength(40, MinimumLength = 3)] string Number)
{
    public IdentityDocument Checked()
    {
        var number = Number.Trim().ToUpperInvariant();
        return Kind != IdentityDocumentKind.NationalId || (number.Length == 8 && number.All(char.IsAsciiDigit))
            ? new(Kind, number)
            : throw ApiException.Invalid("INVALID_NATIONAL_ID", "A Tunisian identity card has eight digits.");
    }
}

public sealed record CustomerInput(
    [Required, StringLength(120, MinimumLength = 1)] string FullName,
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(40, MinimumLength = 4)] string Phone,
    [Required, StringLength(200, MinimumLength = 3)] string Address,
    [Required, StringLength(80, MinimumLength = 1)] string City,
    DateOnly BirthDate,
    [Required, StringLength(40, MinimumLength = 1)] string LicenseNumber,
    DateOnly LicenseIssuedOn,
    bool AcceptsWhatsapp = false);

/// <summary>ExpectedTotalMillimes is the price the customer saw: if it moved meanwhile, nothing is booked.</summary>
public sealed record BookingRequest(
    Guid VehicleId, DateTimeOffset From, DateTimeOffset To, long ExpectedTotalMillimes, PaymentPlan PaymentPlan, PaymentWay PaymentWay,
    [Required, RegularExpression("fr|en")] string Locale, [Required] CustomerInput Customer);

public sealed record BookingCreated(Guid Id, string Code, long TotalMillimes, long AdvanceMillimes, DateTimeOffset ExpiresAt);

internal sealed class BookingService(
    FleetlyDb db, TenantSession session, ReservationService reservations, CatalogCache catalogs, AgencyDirectory directory,
    PaymentService payments, Outbox outbox, LiveUpdates live, TimeProvider clock)
{
    /// <summary>A car waits for days, not minutes: one account cannot hold a whole fleet.</summary>
    private const int MaxUnpaid = 2;

    /// <summary>
    /// Price, reservation and calendar line in one transaction. If two customers want the same car, both get here:
    /// PostgreSQL accepts one line and refuses the other.
    /// </summary>
    public async Task<BookingCreated> BookOnlineAsync(
        Agency agency, Guid userId, Guid idempotencyKey, BookingRequest request, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        RentalPeriod.Ensure(agency, request.From, request.To, now);
        if (request.PaymentWay == PaymentWay.Transfer && !agency.AcceptsTransfer)
        {
            throw ApiException.Conflict("TRANSFER_UNAVAILABLE", "This agency does not take bank transfers.");
        }

        // The messages go to the address that the account proved, never to one that somebody typed.
        var owner = await db.Users.Where(row => row.Id == userId).Select(row => new { row.Email, row.EmailConfirmedAt }).SingleAsync(ct);
        if (owner.EmailConfirmedAt is null)
        {
            throw AccountEndpoints.NotConfirmed();
        }

        request = request with { Customer = request.Customer with { Email = owner.Email } };
        var hash = Fingerprint.Of(request);

        await session.ActForAgencyAsync(ct);
        var customerId = await SaveCustomerAsync(agency.Id, userId, request.Customer, ct); // locks the customer: one booking at a time
        var known = await db.Reservations.SingleOrDefaultAsync(row => row.CustomerId == customerId && row.IdempotencyKey == idempotencyKey, ct);
        if (known is not null)
        {
            // The same click sent twice: the same answer, not a second booking.
            return known.RequestHash == hash
                ? new BookingCreated(known.Id, known.Code, known.TotalMillimes, known.AdvanceMillimes, known.ExpiresAt!.Value)
                : throw ApiException.Invalid("IDEMPOTENCY_REUSED", "This key was already used for another booking.");
        }

        await HoldAsync(request.VehicleId, ct);
        if (await db.Reservations.CountAsync(row => row.CustomerId == customerId && row.Status == ReservationStatus.PendingPayment
                && row.ExpiresAt > now, ct) >= MaxUnpaid)
        {
            throw ApiException.Conflict("TOO_MANY_UNPAID", "Pay or cancel your waiting reservations first.",
                new Dictionary<string, object?> { ["maximum"] = MaxUnpaid });
        }

        var (vehicle, quote) = await PriceAsync(agency, request.VehicleId, request.From, request.To, ct);
        if (quote.TotalMillimes != request.ExpectedTotalMillimes)
        {
            throw ApiException.Conflict("PRICE_CHANGED", "The price changed since the search.",
                new Dictionary<string, object?> { ["totalMillimes"] = quote.TotalMillimes });
        }

        EnsureMayDrive(vehicle.Class, new(request.Customer.BirthDate, request.Customer.LicenseIssuedOn), agency.LocalDay(request.From));
        var expiresAt = Reservation.Deadline(now, agency.HoldHours, request.From.AddMinutes(agency.LateToleranceMinutes));
        var advance = Advance.Of(request.PaymentPlan, quote.TotalMillimes);
        var reservation = Reservation.Create(agency.Id, Numbering.ReservationCode(), customerId, vehicle.Id, vehicle.Class.Id, vehicle.Gearbox,
            ReservationSource.Storefront, request.From, request.To, quote, vehicle.Class.DepositMillimes,
            request.PaymentPlan, request.PaymentWay, advance, request.Locale, idempotencyKey, hash, expiresAt, createdBy: null, now);
        Add(agency, reservation, new DriverInput(request.Customer.FullName, request.Customer.BirthDate,
            request.Customer.LicenseNumber, request.Customer.LicenseIssuedOn), (await db.Customers.SingleAsync(row => row.Id == customerId, ct)).Document());
        reservations.Tell(reservation, CustomerMessageKind.Requested);
        outbox.ToAgency(OutgoingKind.NewBooking, reservation);
        await db.SaveChangesAsync(ct);
        live.CalendarChangedAfterCommit(session);
        return new BookingCreated(reservation.Id, reservation.Code, reservation.TotalMillimes, advance, expiresAt);
    }

    /// <summary>A booking taken at the desk or on the phone. The employee decides: it is firm at once, whatever is paid today.</summary>
    public async Task<Reservation> BookAtDeskAsync(
        Agency agency, Guid employeeId, Guid idempotencyKey, Guid vehicleId, DateTimeOffset from, DateTimeOffset to, string locale,
        CustomerInput input, Guid? existingCustomerId, PaymentInput? payment, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        // A customer already at the desk leaves now, not in the future.
        RentalPeriod.Ensure(agency, from, to, now.AddMinutes(-30));
        var customer = existingCustomerId is { } id
            ? await db.Customers.AsTracking().SingleOrDefaultAsync(row => row.Id == id && row.AnonymizedAt == null, ct) ?? throw ApiException.NotFound("customer")
            : db.Customers.Add(NewCustomer(agency.Id, input, now)).Entity;
        if (existingCustomerId is not null)
        {
            Fill(customer, input, now);
        }

        await db.SaveChangesAsync(ct);
        var hash = Fingerprint.Of(new { vehicleId, from, to, input });
        var known = await db.Reservations.AsTracking().SingleOrDefaultAsync(row => row.CustomerId == customer.Id && row.IdempotencyKey == idempotencyKey, ct);
        if (known is not null)
        {
            return known;
        }

        await HoldAsync(vehicleId, ct);
        var (vehicle, quote) = await PriceAsync(agency, vehicleId, from, to, ct);
        EnsureMayDrive(vehicle.Class, new(input.BirthDate, input.LicenseIssuedOn), agency.LocalDay(from));
        var reservation = Reservation.Create(agency.Id, Numbering.ReservationCode(), customer.Id, vehicle.Id, vehicle.Class.Id, vehicle.Gearbox,
            ReservationSource.Desk, from, to, quote, vehicle.Class.DepositMillimes,
            payment?.AmountMillimes >= quote.TotalMillimes ? PaymentPlan.Full : PaymentPlan.Half,
            payment?.Method == PaymentMethod.BankTransfer ? PaymentWay.Transfer : PaymentWay.OnSite, advanceMillimes: 0, locale, idempotencyKey, hash,
            expiresAt: now, employeeId, now);
        Add(agency, reservation, new DriverInput(input.FullName, input.BirthDate, input.LicenseNumber, input.LicenseIssuedOn), customer.Document());
        await db.SaveChangesAsync(ct);
        await payments.TakeAsync(reservation, payment, quote.TotalMillimes, ct);
        await reservations.ConfirmAsync(agency, reservation, ct);
        return reservation;
    }

    private void Add(Agency agency, Reservation reservation, DriverInput main, IdentityDocument? document)
    {
        db.Reservations.Add(reservation);
        db.Bookings.Add(reservations.Block(agency, reservation));
        var driver = new ContractDriver
        {
            AgencyId = agency.Id,
            ReservationId = reservation.Id,
            FullName = main.FullName.Trim(),
            BirthDate = main.BirthDate,
            LicenseNumber = main.LicenseNumber.Trim(),
            LicenseIssuedOn = main.LicenseIssuedOn,
            IsMain = true,
        };
        driver.Identify(document);
        db.Drivers.Add(driver);
    }

    /// <summary>The catalogue may be a few seconds old: the row itself says whether the car is still in the fleet.</summary>
    private async Task HoldAsync(Guid vehicleId, CancellationToken ct)
    {
        if (!await reservations.LockVehiclesAsync([vehicleId], ct))
        {
            throw ApiException.NotFound("vehicle");
        }

        await reservations.ExpireUnpaidAsync(vehicleId, ct);
    }

    private async Task<(CatalogVehicle Vehicle, PriceQuote Quote)> PriceAsync(
        Agency agency, Guid vehicleId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var catalog = await catalogs.GetAsync(session, db, ct);
        var vehicle = catalog.Vehicles.SingleOrDefault(row => row.Id == vehicleId);
        if (vehicle is null)
        {
            throw ApiException.NotFound("vehicle");
        }

        if (vehicle.OperationEndsOn <= agency.LocalDay(to))
        {
            throw ApiException.Conflict("VEHICLE_TOO_OLD", "This vehicle leaves the rental fleet before the return.");
        }

        var taxes = (await directory.LegalRulesAsync(ct)).TaxesOn(agency.LocalDay(clock.GetUtcNow()));
        return (vehicle, agency.Quote(vehicle.Class, from, to, taxes));
    }

    private static void EnsureMayDrive(CatalogClass vehicleClass, DriverIdentity driver, DateOnly departure) =>
        DriverRules.EnsureMayDrive(driver, vehicleClass.MinDriverAge, vehicleClass.MinLicenseYears, departure);

    /// <summary>Creates or updates the customer of this account, and keeps the row locked until the end.</summary>
    private async Task<Guid> SaveCustomerAsync(Guid agencyId, Guid userId, CustomerInput input, CancellationToken ct) =>
        (await db.Database.SqlQuery<Guid>($"""
            INSERT INTO fleetly.customer AS c (agency_id, id, user_id, full_name, email, phone, address, city, birth_date, license_number, license_issued_on, whatsapp_agreed_at, created_at)
            VALUES ({agencyId}, {Guid.CreateVersion7()}, {userId}, {input.FullName.Trim()}, {input.Email.Trim()}, {input.Phone.Trim()},
              {input.Address.Trim()}, {input.City.Trim()}, {input.BirthDate}, {input.LicenseNumber.Trim()}, {input.LicenseIssuedOn}, {(input.AcceptsWhatsapp ? clock.GetUtcNow().UtcDateTime : null as DateTime?)},
              {clock.GetUtcNow().UtcDateTime})
            ON CONFLICT (agency_id, user_id) DO UPDATE SET full_name = excluded.full_name, email = excluded.email, phone = excluded.phone,
              address = excluded.address, city = excluded.city, birth_date = excluded.birth_date,
              license_number = excluded.license_number, license_issued_on = excluded.license_issued_on,
              whatsapp_agreed_at = CASE WHEN excluded.whatsapp_agreed_at IS NULL THEN NULL ELSE coalesce(c.whatsapp_agreed_at, excluded.whatsapp_agreed_at) END
            RETURNING id AS "Value"
            """).ToListAsync(ct))[0];

    private static Customer NewCustomer(Guid agencyId, CustomerInput input, DateTimeOffset now)
    {
        var customer = new Customer { AgencyId = agencyId, FullName = "", Email = "", Phone = "", Address = "", City = "", CreatedAt = now };
        Fill(customer, input, now);
        return customer;
    }

    private static void Fill(Customer customer, CustomerInput input, DateTimeOffset now)
    {
        customer.FullName = input.FullName.Trim();
        customer.Email = input.Email.Trim();
        customer.Phone = input.Phone.Trim();
        customer.Address = input.Address.Trim();
        customer.City = input.City.Trim();
        customer.BirthDate = input.BirthDate;
        customer.LicenseNumber = input.LicenseNumber.Trim();
        customer.LicenseIssuedOn = input.LicenseIssuedOn;
        customer.WhatsappAgreedAt = input.AcceptsWhatsapp ? customer.WhatsappAgreedAt ?? now : null;
    }
}
