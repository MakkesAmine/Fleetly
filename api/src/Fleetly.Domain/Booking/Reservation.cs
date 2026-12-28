using Fleetly.Domain.Money;

namespace Fleetly.Domain.Booking;

public sealed class Reservation
{
    /// <summary>The time a bank may take between the order and the money.</summary>
    public static readonly TimeSpan TransferTime = TimeSpan.FromHours(72);

    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Code { get; init; }
    public Guid CustomerId { get; init; }
    public Guid VehicleId { get; private set; }
    /// <summary>What was sold. A replacement keeps this price and deposit, whatever the new car is worth.</summary>
    public Guid PromisedClassId { get; init; }
    public Gearbox PromisedGearbox { get; init; }
    public ReservationStatus Status { get; private set; }
    public ReservationSource Source { get; init; }
    public DateTimeOffset StartsAt { get; init; }
    public DateTimeOffset EndsAt { get; private set; }
    public int BilledDays { get; private set; }
    public long TotalMillimes { get; init; }
    public long DepositMillimes { get; init; }
    public required PriceQuote Quote { get; init; }
    public string Locale { get; init; } = "fr";
    public Guid IdempotencyKey { get; init; }
    public required string RequestHash { get; init; }
    /// <summary>Until when the car waits for the advance.</summary>
    public DateTimeOffset? ExpiresAt { get; private set; }
    public PaymentPlan PaymentPlan { get; init; }
    public PaymentWay PaymentWay { get; init; }
    /// <summary>Received, it confirms the reservation. The rest is paid when the keys are handed over.</summary>
    public long AdvanceMillimes { get; init; }
    public string? TransferReference { get; private set; }
    public DateTimeOffset? TransferDeclaredAt { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public string? CancellationReason { get; private set; }
    public Guid? CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }

    public static Reservation Create(
        Guid agencyId, string code, Guid customerId, Guid vehicleId, Guid classId, Gearbox gearbox, ReservationSource source,
        DateTimeOffset startsAt, DateTimeOffset endsAt, PriceQuote quote, long depositMillimes, PaymentPlan plan, PaymentWay way,
        long advanceMillimes, string locale, Guid idempotencyKey, string requestHash, DateTimeOffset expiresAt, Guid? createdBy, DateTimeOffset now)
    {
        var reservation = new Reservation
        {
            AgencyId = agencyId,
            Code = code,
            CustomerId = customerId,
            PromisedClassId = classId,
            PromisedGearbox = gearbox,
            Source = source,
            StartsAt = startsAt,
            TotalMillimes = quote.TotalMillimes,
            DepositMillimes = depositMillimes,
            Quote = quote,
            PaymentPlan = plan,
            PaymentWay = way,
            AdvanceMillimes = advanceMillimes,
            Locale = locale,
            IdempotencyKey = idempotencyKey,
            RequestHash = requestHash,
            CreatedBy = createdBy,
            CreatedAt = now,
        };
        reservation.VehicleId = vehicleId;
        reservation.EndsAt = endsAt;
        reservation.ExpiresAt = expiresAt;
        reservation.BilledDays = quote.Days;
        reservation.Status = ReservationStatus.PendingPayment;
        return reservation;
    }

    public bool IsLive => Status is ReservationStatus.PendingPayment or ReservationStatus.Confirmed or ReservationStatus.InProgress;

    public void Confirm(DateTimeOffset now) =>
        (Status, ConfirmedAt) = (Next(ReservationStatus.Confirmed, ReservationStatus.PendingPayment), now);

    public void Expire() => Status = Next(ReservationStatus.Expired, ReservationStatus.PendingPayment);

    /// <summary>The advance came after the deadline and the car is still free: the reservation takes its place again.</summary>
    public void TakeBack() => Status = Next(ReservationStatus.PendingPayment, ReservationStatus.Expired);

    /// <summary>
    /// The customer says the transfer is made. The bank needs a day or two, so the first declaration gives more time;
    /// the next ones only correct the reference.
    /// </summary>
    public void DeclareTransfer(string reference, DateTimeOffset now, DateTimeOffset latest)
    {
        if (Status != ReservationStatus.PendingPayment)
        {
            throw WrongStatus();
        }

        TransferReference = reference;
        if (TransferDeclaredAt is null)
        {
            TransferDeclaredAt = now;
            ExpiresAt = Earliest(latest, now + TransferTime > ExpiresAt ? now + TransferTime : ExpiresAt!.Value);
        }
    }

    /// <summary>A part of the advance is there: the car waits until the departure for the rest.</summary>
    public void KeepUntil(DateTimeOffset latest) => ExpiresAt = latest;

    /// <summary>The car waits for the advance, but never after the planned departure.</summary>
    public static DateTimeOffset Deadline(DateTimeOffset now, int holdHours, DateTimeOffset latest) => Earliest(latest, now.AddHours(holdHours));

    private static DateTimeOffset Earliest(DateTimeOffset one, DateTimeOffset other) => one < other ? one : other;

    public void Cancel(DateTimeOffset now, string reason) =>
        (Status, CancelledAt, CancellationReason) =
        (Next(ReservationStatus.Cancelled, ReservationStatus.PendingPayment, ReservationStatus.Confirmed), now, reason);

    public void Start() => Status = Next(ReservationStatus.InProgress, ReservationStatus.Confirmed);

    public void Complete() => Status = Next(ReservationStatus.Completed, ReservationStatus.InProgress);

    public void MoveTo(Guid vehicleId)
    {
        if (!IsLive)
        {
            throw WrongStatus();
        }

        VehicleId = vehicleId;
    }

    public void Extend(DateTimeOffset newEnd, int extraDays)
    {
        if (Status != ReservationStatus.InProgress || newEnd <= EndsAt)
        {
            throw WrongStatus();
        }

        EndsAt = newEnd;
        BilledDays += extraDays;
    }

    private ReservationStatus Next(ReservationStatus next, params ReadOnlySpan<ReservationStatus> from) =>
        from.Contains(Status) ? next : throw WrongStatus();

    private BusinessRuleException WrongStatus() => new("RESERVATION_STATUS",
        $"Not possible while the reservation is {Status}.", new Dictionary<string, object?> { ["status"] = Status.ToString() });
}

/// <summary>One line of the shared calendar. It covers the rental and the preparation that follows.</summary>
public sealed class VehicleBooking
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid VehicleId { get; init; }
    public BookingKind Kind { get; init; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public Guid? ReservationId { get; init; }
    public string Title { get; init; } = "";
    public DateTimeOffset? ReleasedAt { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
}

/// <summary>
/// One line of the money received or given back. Never changed: a mistake is corrected by the opposite line, with
/// its reason.
/// </summary>
public sealed class Payment
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid ReservationId { get; init; }
    public PaymentDirection Direction { get; init; }
    public PaymentMethod Method { get; init; }
    public long AmountMillimes { get; init; }
    public string Reference { get; init; } = "";
    public string Note { get; init; } = "";
    public Guid? CorrectsId { get; init; }
    public Guid IdempotencyKey { get; init; }
    public Guid? RecordedBy { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
}

/// <summary>What a reservation costs and what was paid, computed by the database from the invoices and the payments.</summary>
public sealed class ReservationAccount
{
    public Guid AgencyId { get; init; }
    public Guid ReservationId { get; init; }
    public long DueMillimes { get; init; }
    public long ReceivedMillimes { get; init; }
    /// <summary>Above zero, still to receive. Below, to give back.</summary>
    public long BalanceMillimes => DueMillimes - ReceivedMillimes;
}

public sealed class Deposit
{
    public Guid AgencyId { get; init; }
    public Guid ReservationId { get; init; }
    public DepositStatus Status { get; private set; } = DepositStatus.Held;
    public long AmountMillimes { get; init; }
    public long KeptMillimes { get; private set; }
    public string? Reason { get; private set; }
    public DateTimeOffset HeldAt { get; init; }
    public DateTimeOffset? SettledAt { get; private set; }

    public void Settle(long kept, string? reason, DateTimeOffset now)
    {
        if (Status != DepositStatus.Held)
        {
            throw new BusinessRuleException("DEPOSIT_SETTLED", "The deposit is already settled.");
        }

        if (kept < 0 || kept > AmountMillimes)
        {
            throw new BusinessRuleException("DEPOSIT_EXCEEDED", "More than the deposit cannot be kept.",
                new Dictionary<string, object?> { ["maximumMillimes"] = AmountMillimes });
        }

        if (kept > 0 && string.IsNullOrWhiteSpace(reason))
        {
            throw new BusinessRuleException("DEPOSIT_REASON", "Keeping a part of the deposit needs a reason.");
        }

        (Status, KeptMillimes, Reason, SettledAt) =
            (kept == 0 ? DepositStatus.Released : DepositStatus.PartlyKept, kept, kept == 0 ? null : reason, now);
    }
}

public sealed class ContractDriver
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid ReservationId { get; init; }
    public required string FullName { get; init; }
    public DateOnly BirthDate { get; init; }
    public required string LicenseNumber { get; init; }
    public DateOnly LicenseIssuedOn { get; init; }
    public IdentityDocumentKind? IdDocumentKind { get; private set; }
    public string? IdDocumentNumber { get; private set; }
    public bool IsMain { get; init; }

    public People.IdentityDocument? Document() => IdDocumentKind is { } kind ? new(kind, IdDocumentNumber!) : null;

    public void Identify(People.IdentityDocument? document) => (IdDocumentKind, IdDocumentNumber) = (document?.Kind, document?.Number);
}

public sealed class CustomerMessage
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid CustomerId { get; init; }
    public Guid ReservationId { get; init; }
    public CustomerMessageKind Kind { get; init; }
    public IReadOnlyDictionary<string, string> Details { get; init; } = new Dictionary<string, string>();
    /// <summary>The date a reminder is about: the same one is never sent twice.</summary>
    public string? Occasion { get; init; }
    public MessageStatus? EmailStatus { get; init; }
    public MessageStatus? WhatsappStatus { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
