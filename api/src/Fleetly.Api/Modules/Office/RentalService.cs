using System.ComponentModel.DataAnnotations;
using Fleetly.Api.Modules.Payments;
using Fleetly.Api.Modules.Rental;
using Fleetly.Api.Modules.Storefront;
using Fleetly.Api.Modules.Tracking;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Booking;
using Fleetly.Domain.Contracts;
using Fleetly.Domain.Fleet;
using Fleetly.Domain.Money;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Documents;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Office;

public sealed record MarkInput(DamageKind Kind, CarZone Zone, [Range(0, 1)] double X, [Range(0, 1)] double Y, Guid? PhotoFileId);

public sealed record SignatureInput(SignatureMethod Method, [StringLength(280_000)] string? PngBase64);

public sealed record DepartureRequest(
    [Range(0, 2_000_000)] int OdometerKm, [Range(0, 8)] int FuelEighths, [Required, MaxLength(60)] IReadOnlyList<MarkInput> NewMarks,
    [StringLength(1000)] string Note, bool DepositTaken, [Required] SignatureInput Signature, PaymentInput? Payment = null);

public sealed record ReturnRequest(
    [Range(0, 2_000_000)] int OdometerKm, [Range(0, 8)] int FuelEighths, [Required, MaxLength(60)] IReadOnlyList<MarkInput> NewMarks,
    [StringLength(1000)] string Note, [Range(0, long.MaxValue)] long KeptMillimes, [StringLength(300)] string? KeptReason,
    PaymentInput? Payment = null);

public sealed record ReturnPreview(
    DateTimeOffset At, DateTimeOffset PromisedReturn, int LateDays, int MissingFuelEighths, ReturnSettlement Bill,
    long DepositMillimes, int KmDriven, DateTimeOffset? NextDepartureAt);

public sealed record ReturnResult(string? InvoiceNumber, long SupplementMillimes, long LeftToPayMillimes, long DepositBackMillimes, Guid? DamageCaseId, DateTimeOffset? NextDepartureAt);

public sealed record ExtensionPreview(DateTimeOffset NewEnd, int ExtraDays, PriceQuote? Price, bool CarIsFree);

public sealed record ExtensionRequest(DateTimeOffset NewEnd, long ExpectedMillimes, [Required] SignatureInput Signature, PaymentInput? Payment = null);

public sealed record SubstitutionRequest(
    Guid VehicleId, [Range(0, 2_000_000)] int OldOdometerKm, [Range(0, 8)] int OldFuelEighths, [Range(0, 2_000_000)] int NewOdometerKm,
    [Range(0, 8)] int NewFuelEighths, [StringLength(1000)] string Note, [Required] SignatureInput Signature);

public sealed record AddDriverRequest([Required] DriverInput Driver, SignatureInput? Signature);

/// <summary>From the keys given to the customer until the car comes back. Each step is one transaction.</summary>
internal sealed class RentalService(
    FleetlyDb db, TenantSession session, ReservationService reservations, ConflictService conflicts, InvoiceService invoices,
    PaymentService payments, CatalogCache catalogs, AgencyDirectory directory, LiveUpdates live, AuditLog audit, TimeProvider clock)
{
    private static readonly TimeSpan EarlyDeparture = TimeSpan.FromHours(2);

    // ------------------------------------------------------------ departure

    public async Task DepartAsync(Agency agency, Guid id, DepartureRequest request, CancellationToken ct)
    {
        var (reservation, vehicle) = await OpenAsync(id, ReservationStatus.Confirmed, ct);
        var now = clock.GetUtcNow();
        if (now < reservation.StartsAt - EarlyDeparture || now >= reservation.EndsAt)
        {
            throw ApiException.Invalid("NOT_THE_DAY", "The car is handed over on the day of departure.",
                new Dictionary<string, object?> { ["startsAt"] = reservation.StartsAt });
        }

        if (reservation.DepositMillimes > 0 && !request.DepositTaken)
        {
            throw ApiException.Invalid("DEPOSIT_MISSING", "Hold the deposit first.");
        }

        EnsurePapers(agency, vehicle, reservation.EndsAt);
        EnsureOdometer(vehicle, request.OdometerKm);
        var drivers = await db.Drivers.Where(row => row.ReservationId == id).OrderByDescending(row => row.IsMain).ThenBy(row => row.FullName).ToListAsync(ct);
        var vehicleClass = await db.Classes.SingleAsync(row => row.Id == vehicle.ClassId, ct);
        foreach (var driver in drivers)
        {
            DriverRules.EnsureMayDrive(new(driver.BirthDate, driver.LicenseIssuedOn), vehicleClass.MinDriverAge, vehicleClass.MinLicenseYears, agency.LocalDay(now));
        }

        if (drivers.Find(driver => driver.Document() is null) is { } unknown)
        {
            throw ApiException.Invalid("IDENTITY_MISSING", "Write the identity document of every driver in the contract first.",
                new Dictionary<string, object?> { ["driver"] = unknown.FullName });
        }

        // The rest of the price changes hands with the keys, never after them.
        var account = await db.AccountAsync(id, ct);
        await payments.TakeAsync(reservation, request.Payment, account.BalanceMillimes, ct);
        var received = account.ReceivedMillimes + (request.Payment?.AmountMillimes ?? 0);
        if (received < account.DueMillimes)
        {
            throw ApiException.Conflict("BALANCE_DUE", "The rest of the price is paid before the keys are handed over.",
                new Dictionary<string, object?> { ["amountMillimes"] = account.DueMillimes - received });
        }

        if (now < reservation.StartsAt)
        {
            // The customer came early: the calendar follows, and refuses if the car is still being prepared.
            var line = await LineAsync(reservation, ct);
            line.StartsAt = now;
        }

        var handover = NewHandover(reservation, vehicle.Id, HandoverDirection.Out, now, request.OdometerKm, request.FuelEighths, request.Note);
        await AddMarksAsync(handover, request.NewMarks, null, ct);
        (vehicle.OdometerKm, vehicle.FuelEighths) = (request.OdometerKm, request.FuelEighths);
        db.Deposits.Add(new Deposit { AgencyId = agency.Id, ReservationId = id, AmountMillimes = reservation.DepositMillimes, HeldAt = now });
        reservation.Start();
        await db.SaveChangesAsync(ct);

        var contract = await db.Contracts.AsTracking().SingleAsync(row => row.ReservationId == id, ct);
        var customer = await db.Customers.SingleAsync(row => row.Id == reservation.CustomerId, ct);
        var terms = await db.Terms.OrderByDescending(row => row.Version).FirstAsync(ct);
        var (signature, signatureFile) = Sign(id, request.Signature, now);
        var marks = await db.OpenMarksAsync(vehicle.Id, ct);
        var content = new ContractContent(
            await db.NextAsync(NumberedDocument.Contract, agency.LocalDay(now).Year, ct), reservation.Code, reservation.Locale, agency.TimeZone,
            agency.Snapshot(), customer.Snapshot(), [.. drivers.Select(driver => driver.Snapshot())], vehicle.Snapshot(), reservation.StartsAt, reservation.EndsAt,
            reservation.Quote, reservation.DepositMillimes, contract.Form ?? ContractForm.Default(agency, vehicle.Fuel),
            new DepartureSnapshot(now, request.OdometerKm, request.FuelEighths, marks.ToSnapshots(), request.Note.Trim()),
            terms.Version, terms.BodyIn(reservation.Locale), now, request.Signature.Method, await EmployeeAsync(ct), received);
        var pdf = Fingerprint.File(agency.Id, id, DocumentFileKind.Contract, "application/pdf", PdfDocuments.Contract(content, signature), now);
        db.Files.Add(pdf);
        contract.Sign(content, Fingerprint.Of(content), terms.Id, pdf.Id, signatureFile, session.UserId!.Value);
        audit.Write("contract.signed", content.Number, ("reservation", reservation.Code), ("vehicle", vehicle.Plate));
        await db.SaveChangesAsync(ct);
        live.CalendarChangedAfterCommit(session);
    }

    // ------------------------------------------------------------ return

    public async Task<ReturnPreview> PreviewReturnAsync(Agency agency, Guid id, int odometerKm, int fuelEighths, CancellationToken ct)
    {
        var reservation = await db.Reservations.SingleOrDefaultAsync(row => row.Id == id && row.Status == ReservationStatus.InProgress, ct)
            ?? throw ApiException.NotFound("reservation");
        var (bill, departure) = await SettleAsync(agency, reservation, fuelEighths, ct);
        return new ReturnPreview(clock.GetUtcNow(), reservation.EndsAt, bill.LateDays, bill.MissingFuelEighths, bill, reservation.DepositMillimes,
            odometerKm - departure.OdometerKm, await NextDepartureAsync(reservation, ct));
    }

    public async Task<ReturnResult> ReturnAsync(Agency agency, Guid id, ReturnRequest request, CancellationToken ct)
    {
        var (reservation, vehicle) = await OpenAsync(id, ReservationStatus.InProgress, ct);
        var now = clock.GetUtcNow();
        EnsureOdometer(vehicle, request.OdometerKm);
        var (bill, _) = await SettleAsync(agency, reservation, request.FuelEighths, ct);
        var deposit = await db.Deposits.AsTracking().SingleAsync(row => row.ReservationId == id, ct);
        deposit.Settle(request.KeptMillimes, request.KeptReason?.Trim(), now);
        (vehicle.OdometerKm, vehicle.FuelEighths) = (request.OdometerKm, request.FuelEighths);
        var handover = NewHandover(reservation, vehicle.Id, HandoverDirection.In, now, request.OdometerKm, request.FuelEighths, request.Note);

        DamageCase? damage = null;
        if (request.NewMarks.Count > 0)
        {
            damage = new DamageCase
            {
                AgencyId = agency.Id,
                VehicleId = vehicle.Id,
                ReservationId = id,
                OpenedAt = now,
                Description = request.KeptReason?.Trim() is { Length: > 0 } reason ? reason : $"{reservation.Code}",
                ExcessMillimes = reservation.DepositMillimes,
                ChargedMillimes = request.KeptMillimes,
            };
            db.DamageCases.Add(damage);
        }

        await AddMarksAsync(handover, request.NewMarks, damage?.Id, ct);
        var next = await NextDepartureAsync(reservation, ct);
        var line = await LineAsync(reservation, ct);
        // Preparation starts now. If the next customer is close, it is shorter: their reservation is never pushed.
        var ready = now.AddMinutes(agency.PreparationMinutes);
        var nextLine = await db.Bookings.Where(row => row.VehicleId == vehicle.Id && row.ReleasedAt == null && row.StartsAt > line.StartsAt && row.Id != line.Id)
            .OrderBy(row => row.StartsAt).Select(row => (DateTimeOffset?)row.StartsAt).FirstOrDefaultAsync(ct);
        line.EndsAt = nextLine is { } limit && limit < ready ? limit : ready;

        reservation.Complete();
        var contract = await db.Contracts.AsTracking().SingleAsync(row => row.ReservationId == id, ct);
        contract.Close(now);
        reservations.Tell(reservation, CustomerMessageKind.Closed);
        await db.SaveChangesAsync(ct);

        var total = (await db.AccountAsync(id, ct)).BalanceMillimes + bill.TotalMillimes;
        await payments.TakeAsync(reservation, request.Payment, total, ct);
        Invoice? invoice = null;
        if (!bill.IsEmpty)
        {
            var customer = await db.Customers.SingleAsync(row => row.Id == reservation.CustomerId, ct);
            invoice = await invoices.IssueSupplementAsync(agency, reservation, customer, bill, await TaxesAsync(agency, ct), ct);
        }

        audit.Write("rental.closed", contract.Number!, ("vehicle", vehicle.Plate), ("kept", DepositText(request.KeptMillimes)));
        await db.SaveChangesAsync(ct);
        live.CalendarChangedAfterCommit(session);
        return new ReturnResult(invoice?.Number, bill.TotalMillimes, total - (request.Payment?.AmountMillimes ?? 0), reservation.DepositMillimes - request.KeptMillimes, damage?.Id, next);
    }

    private async Task<(ReturnSettlement Bill, Handover Departure)> SettleAsync(Agency agency, Reservation reservation, int fuel, CancellationToken ct)
    {
        var departure = await db.Handovers.SingleAsync(row => row.ReservationId == reservation.Id && row.VehicleId == reservation.VehicleId
            && row.Direction == HandoverDirection.Out, ct);
        return (ReturnSettlement.Compute(reservation.Quote, reservation.EndsAt, clock.GetUtcNow(), agency.LateToleranceMinutes,
            departure.FuelEighths, fuel, agency.FuelFeeMillimes, await TaxesAsync(agency, ct)), departure);
    }

    // ------------------------------------------------------------ amendments of a signed contract

    public async Task<ExtensionPreview> PreviewExtensionAsync(Agency agency, Guid id, DateTimeOffset newEnd, CancellationToken ct)
    {
        var reservation = await db.Reservations.SingleOrDefaultAsync(row => row.Id == id && row.Status == ReservationStatus.InProgress, ct)
            ?? throw ApiException.NotFound("reservation");
        var (days, price) = await PriceExtensionAsync(agency, reservation, newEnd, ct);
        var blockedUntil = newEnd.AddMinutes(agency.PreparationMinutes);
        var taken = await db.Bookings.AnyAsync(row => row.VehicleId == reservation.VehicleId && row.ReleasedAt == null && row.ReservationId != id
            && row.StartsAt < blockedUntil && row.EndsAt > reservation.EndsAt, ct);
        return new ExtensionPreview(newEnd, days, price, !taken);
    }

    public async Task ExtendAsync(Agency agency, Guid id, ExtensionRequest request, CancellationToken ct)
    {
        var (reservation, vehicle) = await OpenAsync(id, ReservationStatus.InProgress, ct);
        var now = clock.GetUtcNow();
        var (days, price) = await PriceExtensionAsync(agency, reservation, request.NewEnd, ct);
        if ((price?.TotalMillimes ?? 0) != request.ExpectedMillimes)
        {
            throw ApiException.Conflict("PRICE_CHANGED", "The price changed.", new Dictionary<string, object?> { ["totalMillimes"] = price?.TotalMillimes ?? 0 });
        }

        EnsurePapers(agency, vehicle, request.NewEnd);
        var previousEnd = reservation.EndsAt;
        var line = await LineAsync(reservation, ct);
        var end = request.NewEnd.AddMinutes(agency.PreparationMinutes);
        line.EndsAt = end > line.EndsAt ? end : line.EndsAt; // the calendar refuses if the next customer is in the way
        reservation.Extend(request.NewEnd, days);
        await db.SaveChangesAsync(ct);

        await AmendAsync(agency, reservation, AmendmentKind.Extension, request.Signature, now, content => content with
        {
            PreviousEnd = previousEnd,
            NewEnd = request.NewEnd,
            Price = price,
        }, ct);
        if (price is not null)
        {
            var balance = (await db.AccountAsync(id, ct)).BalanceMillimes;
            await payments.TakeAsync(reservation, request.Payment, balance + price.TotalMillimes, ct);
            var customer = await db.Customers.SingleAsync(row => row.Id == reservation.CustomerId, ct);
            await invoices.IssueRentalAsync(agency, reservation, customer, price, InvoiceKind.Supplement, ct);
        }

        reservations.Tell(reservation, CustomerMessageKind.Extended, ("end", request.NewEnd.ToString("O", null)));
        await db.SaveChangesAsync(ct);
        live.CalendarChangedAfterCommit(session);
    }

    private async Task<(int Days, PriceQuote? Price)> PriceExtensionAsync(Agency agency, Reservation reservation, DateTimeOffset newEnd, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (newEnd <= reservation.EndsAt || newEnd <= now || newEnd > reservation.StartsAt.AddDays(RentalPeriod.MaxDays))
        {
            throw ApiException.Invalid("INVALID_PERIOD", "The new return must be later than the planned one.",
                new Dictionary<string, object?> { ["maximumDays"] = RentalPeriod.MaxDays });
        }

        if (!agency.IsOpenAt(newEnd))
        {
            throw ApiException.Invalid("AGENCY_CLOSED", "The agency is closed at this time.", new Dictionary<string, object?>
            {
                ["opensAt"] = agency.OpensAt.ToString("HH:mm", null),
                ["closesAt"] = agency.ClosesAt.ToString("HH:mm", null),
            });
        }

        var days = PriceCalculator.BilledDays(reservation.StartsAt, newEnd, agency.LateToleranceMinutes) - reservation.BilledDays;
        if (days <= 0)
        {
            return (0, null); // the day was already paid
        }

        var catalog = await catalogs.GetAsync(session, db, ct);
        var promised = catalog.Classes.Single(row => row.Id == reservation.PromisedClassId);
        var from = reservation.StartsAt.AddDays(reservation.BilledDays);
        return (days, agency.Quote(promised, from, from.AddDays(days), await TaxesAsync(agency, ct)));
    }

    /// <summary>Another car during the rental, at the same price: the customer leaves with it and signs the change.</summary>
    public async Task SubstituteAsync(Agency agency, Guid id, SubstitutionRequest request, CancellationToken ct)
    {
        var known = await db.Reservations.Where(row => row.Id == id).Select(row => (Guid?)row.VehicleId).SingleOrDefaultAsync(ct)
            ?? throw ApiException.NotFound("reservation");
        if (!await reservations.LockVehiclesAsync([known, request.VehicleId], ct))
        {
            throw ApiException.NotFound("vehicle");
        }

        var (reservation, old) = await OpenAsync(id, ReservationStatus.InProgress, ct);
        await reservations.ExpireUnpaidAsync(request.VehicleId, ct);
        var now = clock.GetUtcNow();
        await conflicts.EnsureSubstituteAsync(agency, reservation, request.VehicleId, now, ct);
        var car = await db.Vehicles.AsTracking().SingleAsync(row => row.Id == request.VehicleId, ct);
        EnsureOdometer(old, request.OldOdometerKm);
        EnsureOdometer(car, request.NewOdometerKm);

        // Fuel used in the first car is not charged: the change is not the customer's choice.
        NewHandover(reservation, old.Id, HandoverDirection.In, now, request.OldOdometerKm, request.OldFuelEighths, request.Note);
        NewHandover(reservation, car.Id, HandoverDirection.Out, now, request.NewOdometerKm, request.NewFuelEighths, "");
        (old.OdometerKm, old.FuelEighths) = (request.OldOdometerKm, request.OldFuelEighths);
        (car.OdometerKm, car.FuelEighths) = (request.NewOdometerKm, request.NewFuelEighths);
        var line = await LineAsync(reservation, ct);
        line.EndsAt = now.AddMinutes(agency.PreparationMinutes) < line.EndsAt ? now.AddMinutes(agency.PreparationMinutes) : line.EndsAt;
        reservation.MoveTo(car.Id);
        db.Bookings.Add(new VehicleBooking
        {
            AgencyId = agency.Id,
            VehicleId = car.Id,
            Kind = BookingKind.Rental,
            ReservationId = id,
            StartsAt = now,
            EndsAt = reservation.EndsAt > now ? reservation.EndsAt.AddMinutes(agency.PreparationMinutes) : now.AddMinutes(agency.PreparationMinutes),
            CreatedAt = now,
        });
        await db.SaveChangesAsync(ct);
        await AmendAsync(agency, reservation, AmendmentKind.VehicleChange, request.Signature, now, content => content with
        {
            PreviousVehicle = old.Snapshot(),
            NewVehicle = car.Snapshot(),
            OdometerKm = request.NewOdometerKm,
            FuelEighths = request.NewFuelEighths,
        }, ct);
        reservations.Tell(reservation, CustomerMessageKind.VehicleChanged, ("from", old.Name), ("to", car.Name));
        await db.SaveChangesAsync(ct);
        live.CalendarChangedAfterCommit(session);
    }

    /// <summary>Before the signature the driver joins the draft; after it, an amendment is signed.</summary>
    public async Task AddDriverAsync(Agency agency, Guid id, AddDriverRequest request, CancellationToken ct)
    {
        var reservation = await reservations.LockAsync(id, ct);
        if (reservation.Status is not (ReservationStatus.Confirmed or ReservationStatus.InProgress))
        {
            throw ApiException.Conflict("RESERVATION_STATUS", "This reservation is not waiting for a driver.",
                new Dictionary<string, object?> { ["status"] = reservation.Status.ToString() });
        }

        var now = clock.GetUtcNow();
        var vehicle = await db.Vehicles.SingleAsync(row => row.Id == reservation.VehicleId, ct);
        var vehicleClass = await db.Classes.SingleAsync(row => row.Id == vehicle.ClassId, ct);
        DriverRules.EnsureMayDrive(new(request.Driver.BirthDate, request.Driver.LicenseIssuedOn), vehicleClass.MinDriverAge, vehicleClass.MinLicenseYears,
            agency.LocalDay(reservation.StartsAt > now ? reservation.StartsAt : now));
        if (await db.Drivers.CountAsync(row => row.ReservationId == id, ct) >= 4)
        {
            throw ApiException.Conflict("TOO_MANY_DRIVERS", "Four drivers at most.");
        }

        var driver = new ContractDriver
        {
            AgencyId = agency.Id,
            ReservationId = id,
            FullName = request.Driver.FullName.Trim(),
            BirthDate = request.Driver.BirthDate,
            LicenseNumber = request.Driver.LicenseNumber.Trim(),
            LicenseIssuedOn = request.Driver.LicenseIssuedOn,
        };
        driver.Identify(request.Driver.Document?.Checked());
        if (reservation.Status == ReservationStatus.InProgress && driver.Document() is null)
        {
            throw ApiException.Invalid("IDENTITY_MISSING", "Write the identity document of this driver.",
                new Dictionary<string, object?> { ["driver"] = driver.FullName });
        }

        db.Drivers.Add(driver);
        await db.SaveChangesAsync(ct);
        if (reservation.Status == ReservationStatus.InProgress)
        {
            await AmendAsync(agency, reservation, AmendmentKind.DriverAdded, request.Signature ?? throw ApiException.Invalid("SIGNATURE_MISSING", "The signature is missing."),
                now, content => content with { Driver = driver.Snapshot() }, ct);
        }
    }

    public async Task RemoveDriverAsync(Guid id, Guid driverId, CancellationToken ct)
    {
        var reservation = await reservations.LockAsync(id, ct);
        if (reservation.Status != ReservationStatus.Confirmed)
        {
            throw ApiException.Conflict("DOCUMENT_FROZEN", "The contract is signed.");
        }

        if (await db.Drivers.Where(row => row.Id == driverId && row.ReservationId == id && !row.IsMain).ExecuteDeleteAsync(ct) == 0)
        {
            throw ApiException.NotFound("driver");
        }
    }

    private async Task AmendAsync(
        Agency agency, Reservation reservation, AmendmentKind kind, SignatureInput signing, DateTimeOffset now,
        Func<AmendmentContent, AmendmentContent> complete, CancellationToken ct)
    {
        var contract = await db.Contracts.SingleAsync(row => row.ReservationId == reservation.Id, ct);
        var sequence = await db.Amendments.CountAsync(row => row.ContractId == contract.Id, ct) + 1; // the reservation is locked
        var customer = await db.Customers.Where(row => row.Id == reservation.CustomerId).Select(row => row.FullName).SingleAsync(ct);
        var (signature, signatureFile) = Sign(reservation.Id, signing, now);
        var content = complete(new AmendmentContent(contract.Number!, sequence, kind, reservation.Locale, agency.TimeZone, agency.Snapshot(), customer,
            now, signing.Method, await EmployeeAsync(ct), null, null, null, null, null, null, null, null));
        var pdf = Fingerprint.File(agency.Id, reservation.Id, DocumentFileKind.Amendment, "application/pdf", PdfDocuments.Amendment(content, signature), now);
        db.Files.Add(pdf);
        db.Amendments.Add(new ContractAmendment
        {
            AgencyId = agency.Id,
            ContractId = contract.Id,
            Sequence = sequence,
            Kind = kind,
            Content = content,
            ContentSha256 = Fingerprint.Of(content),
            PdfFileId = pdf.Id,
            SignatureFileId = signatureFile,
            SignatureMethod = signing.Method,
            SignedAt = now,
            SignedBy = session.UserId,
        });
        audit.Write("contract.amended", $"{contract.Number}/{sequence}", ("kind", kind.ToString()));
        await db.SaveChangesAsync(ct);
    }

    // ------------------------------------------------------------ shared steps

    /// <summary>The car first, then the reservation: always the same order, so two actions never block each other.</summary>
    private async Task<(Reservation Reservation, Vehicle Vehicle)> OpenAsync(Guid id, ReservationStatus expected, CancellationToken ct)
    {
        var vehicleId = await db.Reservations.Where(row => row.Id == id).Select(row => (Guid?)row.VehicleId).SingleOrDefaultAsync(ct)
            ?? throw ApiException.NotFound("reservation");
        await reservations.LockVehiclesAsync([vehicleId], ct);
        var reservation = await reservations.LockAsync(id, ct);
        if (reservation.Status != expected || reservation.VehicleId != vehicleId)
        {
            throw ApiException.Conflict("RESERVATION_STATUS", $"Not possible while the reservation is {reservation.Status}.",
                new Dictionary<string, object?> { ["status"] = reservation.Status.ToString() });
        }

        return (reservation, await db.Vehicles.AsTracking().SingleAsync(row => row.Id == vehicleId, ct));
    }

    private Task<VehicleBooking> LineAsync(Reservation reservation, CancellationToken ct) => db.Bookings.AsTracking()
        .SingleAsync(row => row.ReservationId == reservation.Id && row.VehicleId == reservation.VehicleId && row.ReleasedAt == null, ct);

    private Task<DateTimeOffset?> NextDepartureAsync(Reservation reservation, CancellationToken ct) => db.Reservations
        .Where(row => row.VehicleId == reservation.VehicleId && row.Id != reservation.Id && row.Status == ReservationStatus.Confirmed)
        .OrderBy(row => row.StartsAt).Select(row => (DateTimeOffset?)row.StartsAt).FirstOrDefaultAsync(ct);

    private Handover NewHandover(Reservation reservation, Guid vehicleId, HandoverDirection direction, DateTimeOffset at, int km, int fuel, string note)
    {
        var handover = new Handover
        {
            AgencyId = reservation.AgencyId,
            ReservationId = reservation.Id,
            VehicleId = vehicleId,
            Direction = direction,
            At = at,
            OdometerKm = km,
            FuelEighths = fuel,
            Note = note.Trim(),
            ByUser = session.UserId,
        };
        db.Handovers.Add(handover);
        return handover;
    }

    private async Task AddMarksAsync(Handover handover, IReadOnlyList<MarkInput> marks, Guid? damageCaseId, CancellationToken ct)
    {
        var photos = marks.Select(mark => mark.PhotoFileId).OfType<Guid>().ToHashSet();
        if (photos.Count > 0 && await db.Files.CountAsync(file => photos.Contains(file.Id) && file.Kind == DocumentFileKind.Photo
                && file.ReservationId == handover.ReservationId, ct) != photos.Count)
        {
            throw ApiException.NotFound("photo");
        }

        db.DamageMarks.AddRange(marks.Select(mark => new DamageMark
        {
            AgencyId = handover.AgencyId,
            VehicleId = handover.VehicleId,
            HandoverId = handover.Id,
            DamageCaseId = damageCaseId,
            PhotoFileId = mark.PhotoFileId,
            Kind = mark.Kind,
            Zone = mark.Zone,
            X = mark.X,
            Y = mark.Y,
            NotedAt = handover.At,
        }));
    }

    private (byte[]? Image, Guid? FileId) Sign(Guid reservationId, SignatureInput input, DateTimeOffset now)
    {
        if (input.Method == SignatureMethod.Paper)
        {
            return (null, null);
        }

        var image = Pictures.ReadSignature(input.PngBase64);
        var file = Fingerprint.File(session.AgencyId, reservationId, DocumentFileKind.Signature, "image/png", image, now);
        db.Files.Add(file);
        return (image, file.Id);
    }

    private Task<string> EmployeeAsync(CancellationToken ct) =>
        db.Members.Where(row => row.UserId == session.UserId).Select(row => row.DisplayName).SingleAsync(ct);

    private async Task<TaxRates> TaxesAsync(Agency agency, CancellationToken ct) =>
        (await directory.LegalRulesAsync(ct)).TaxesOn(agency.LocalDay(clock.GetUtcNow()));

    private static void EnsurePapers(Agency agency, Vehicle vehicle, DateTimeOffset until)
    {
        var last = agency.LocalDay(until);
        if (vehicle.PapersValidUntil is not { } papers || papers < last)
        {
            throw ApiException.Conflict("PAPERS_EXPIRED", "A paper of this car is missing or expires before the return.",
                new Dictionary<string, object?> { ["validUntil"] = vehicle.PapersValidUntil });
        }

        if (vehicle.OperationEndsOn <= last)
        {
            throw ApiException.Conflict("VEHICLE_TOO_OLD", "This vehicle leaves the rental fleet before the return.");
        }
    }

    private static void EnsureOdometer(Vehicle vehicle, int km)
    {
        if (km < vehicle.OdometerKm)
        {
            throw ApiException.Invalid("ODOMETER_BACKWARDS", "The odometer cannot go back.",
                new Dictionary<string, object?> { ["lastKm"] = vehicle.OdometerKm });
        }
    }

    private static string DepositText(long millimes) => millimes.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
