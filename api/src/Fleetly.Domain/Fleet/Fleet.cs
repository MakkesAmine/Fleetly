namespace Fleetly.Domain.Fleet;

public sealed class VehicleClass
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Name { get; set; }
    public VehicleCategory Category { get; set; }
    public int Rank { get; set; }
    public long DailyRateMillimes { get; set; }
    public long DepositMillimes { get; set; }
    public int MinDriverAge { get; set; }
    public int MinLicenseYears { get; set; }
}

public sealed class PricingRule
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid ClassId { get; init; }
    public required string Name { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public int Weekdays { get; set; } = 127;
    public long DailyRateMillimes { get; set; }
    public int Priority { get; set; } = 1;
}

public sealed class Vehicle
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid ClassId { get; set; }
    public required string Name { get; set; }
    public required string Plate { get; init; }
    public VehicleBody Body { get; init; }
    public required string Paint { get; set; }
    /// <summary>The picture that shows this model, or nothing: the car is then drawn.</summary>
    public string? PhotoKey { get; set; }
    public int? ModelYear { get; set; }
    public FuelType Fuel { get; init; }
    public Gearbox Gearbox { get; init; }
    public int Seats { get; init; }
    public int FiscalPower { get; init; }
    public DateOnly FirstRegisteredOn { get; init; }
    public DateOnly EnteredOn { get; init; }
    public DateOnly OperationEndsOn { get; init; }
    public int OdometerKm { get; set; }
    public int FuelEighths { get; set; } = 8;
    public VehicleStatus Status { get; private set; } = VehicleStatus.Active;
    public DateOnly? LeftOn { get; private set; }
    /// <summary>The first paper to expire, or nothing while one is missing. Written by the database only.</summary>
    public DateOnly? PapersValidUntil { get; private set; }

    public void Leave(VehicleStatus status, DateOnly day)
    {
        if (Status != VehicleStatus.Active || status == VehicleStatus.Active)
        {
            throw new BusinessRuleException("VEHICLE_NOT_ACTIVE", "Only an active vehicle can leave the fleet.");
        }

        Status = status;
        LeftOn = day;
    }
}

public sealed class VehicleDocument
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid VehicleId { get; init; }
    public VehicleDocumentKind Kind { get; init; }
    public required string Reference { get; init; }
    public DateOnly IssuedOn { get; init; }
    public DateOnly ExpiresOn { get; init; }
    public DateTimeOffset? SupersededAt { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class MaintenancePlan
{
    public Guid AgencyId { get; init; }
    public Guid VehicleId { get; init; }
    public MaintenanceTask Task { get; init; }
    public int? EveryKm { get; set; }
    public int? EveryMonths { get; set; }
    public int LastKm { get; set; }
    public DateOnly LastDoneOn { get; set; }
}

public sealed class MaintenanceLog
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid VehicleId { get; init; }
    public required string Task { get; init; }
    public DateOnly DoneOn { get; init; }
    public int OdometerKm { get; init; }
    public long CostMillimes { get; init; }
    public string Garage { get; init; } = "";
    public string Note { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class DamageCase
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid VehicleId { get; init; }
    public Guid? ReservationId { get; init; }
    public Guid? BookingId { get; set; }
    public DamageCaseStatus Status { get; private set; } = DamageCaseStatus.Open;
    public required string Description { get; set; }
    public long? EstimateMillimes { get; set; }
    public long ExcessMillimes { get; init; }
    public long ChargedMillimes { get; set; }
    public long? RepairMillimes { get; private set; }
    public DateTimeOffset OpenedAt { get; init; }
    public DateTimeOffset? ClosedAt { get; private set; }

    public void StartRepair()
    {
        EnsureOpen();
        Status = DamageCaseStatus.InRepair;
    }

    public void Close(long repairMillimes, DateTimeOffset now)
    {
        EnsureOpen();
        Status = DamageCaseStatus.Closed;
        RepairMillimes = repairMillimes;
        ClosedAt = now;
    }

    private void EnsureOpen()
    {
        if (Status == DamageCaseStatus.Closed)
        {
            throw new BusinessRuleException("DAMAGE_CASE_CLOSED", "This damage case is already closed.");
        }
    }
}

public sealed class DamageMark
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid VehicleId { get; init; }
    public Guid? HandoverId { get; init; }
    public Guid? DamageCaseId { get; set; }
    public Guid? PhotoFileId { get; init; }
    public DamageKind Kind { get; init; }
    public CarZone Zone { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public DateTimeOffset NotedAt { get; init; }
    public DateTimeOffset? RepairedAt { get; set; }
}

public sealed class Expense
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid? VehicleId { get; init; }
    public Guid? MaintenanceLogId { get; init; }
    public Guid? DamageCaseId { get; init; }
    public ExpenseCategory Category { get; init; }
    public long AmountMillimes { get; init; }
    public DateOnly SpentOn { get; init; }
    public string Note { get; init; } = "";
    public Guid? CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class Alert
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid VehicleId { get; init; }
    public AlertKind Kind { get; init; }
    public required string Subject { get; init; }
    public IReadOnlyDictionary<string, string> Details { get; init; } = new Dictionary<string, string>();
    public DateTimeOffset OpenedAt { get; init; }
    public DateTimeOffset? ClosedAt { get; set; }
    public DateTimeOffset? AcknowledgedAt { get; set; }
    public Guid? AcknowledgedBy { get; set; }
}
