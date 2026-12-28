using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Fleetly.Api.Modules.Storefront;
using Fleetly.Api.Modules.Tracking;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Fleet;
using Fleetly.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Office;

public enum VehicleState { Free, OnTheRoad, Workshop, Gone }

public sealed record FleetVehicle(
    Guid Id, string Name, string Plate, Guid ClassId, string ClassName, VehicleBody Body, string Paint, string? PhotoKey, int? ModelYear, FuelType Fuel, Gearbox Gearbox, int Seats,
    int FiscalPower, int OdometerKm, int FuelEighths, DateOnly FirstRegisteredOn, DateOnly OperationEndsOn, DateOnly? PapersValidUntil,
    VehicleState State, DueLevel Maintenance, int OpenDamages);

public sealed record PaperDto(VehicleDocumentKind Kind, string Reference, DateOnly IssuedOn, DateOnly ExpiresOn);

public sealed record PlanDto(MaintenanceTask Task, int? EveryKm, int? EveryMonths, int LastKm, DateOnly LastDoneOn, MaintenanceDue Due);

public sealed record MaintenanceLogDto(string Task, DateOnly DoneOn, int OdometerKm, long CostMillimes, string Garage, string Note);

public sealed record DamageCaseDto(
    Guid Id, Guid VehicleId, string VehicleName, string Plate, Guid? ReservationId, string? ReservationCode, DamageCaseStatus Status, string Description,
    long? EstimateMillimes, long ExcessMillimes, long ChargedMillimes, long? RepairMillimes, DateTimeOffset OpenedAt, DateTimeOffset? ClosedAt);

public sealed record VehicleMoney(long RevenueMillimes, long CostMillimes, int Rentals);

public sealed record VehicleDetail(
    FleetVehicle Vehicle, IReadOnlyList<PaperDto> Papers, DateOnly NextInspectionBy, IReadOnlyList<PlanDto> Plan, IReadOnlyList<MaintenanceLogDto> Logs,
    IReadOnlyList<MarkDto> Marks, IReadOnlyList<DamageCaseDto> Damages, IReadOnlyList<OfficeReservation> Upcoming, VehicleMoney? Money);

public sealed record NewVehicleRequest(
    Guid ClassId, [Required, StringLength(60, MinimumLength = 2)] string Name, [Required, StringLength(20, MinimumLength = 3)] string Plate,
    VehicleBody Body, [Required, RegularExpression("^#[0-9A-Fa-f]{6}$")] string Paint, FuelType Fuel, Gearbox Gearbox, [Range(1, 9)] int Seats,
    [Range(1, 40)] int FiscalPower, DateOnly FirstRegisteredOn, [Range(0, 2_000_000)] int OdometerKm,
    [RegularExpression(VehicleLook.PhotoKeyPattern)] string? PhotoKey, [Range(1980, 2100)] int? ModelYear);

/// <summary>How the car is presented. Its plate, engine and first registration never change.</summary>
public sealed record VehicleLook(
    [Required, StringLength(60, MinimumLength = 2)] string Name, [Required, RegularExpression("^#[0-9A-Fa-f]{6}$")] string Paint,
    [RegularExpression(VehicleLook.PhotoKeyPattern)] string? PhotoKey, [Range(1980, 2100)] int? ModelYear)
{
    public const string PhotoKeyPattern = "^[a-z0-9][a-z0-9-]{1,39}$";
}

public sealed record PaperRequest(VehicleDocumentKind Kind, [Required, StringLength(60, MinimumLength = 1)] string Reference, DateOnly IssuedOn, DateOnly ExpiresOn);

public sealed record LeaveRequest(VehicleStatus Status);

public sealed record LeaveResult(int FleetLeft, long LegalMinimum);

public sealed record OdometerRequest([Range(0, 2_000_000)] int OdometerKm, [Required, StringLength(200, MinimumLength = 3)] string Reason);

public sealed record PlanRequest([Range(100, 500_000)] int? EveryKm, [Range(1, 240)] int? EveryMonths);

public sealed record MaintenanceRequest(
    [Required, MinLength(1), MaxLength(11)] IReadOnlyList<MaintenanceTask> Tasks, DateOnly DoneOn, [Range(0, 2_000_000)] int OdometerKm,
    [Range(0, 1_000_000_000)] long CostMillimes, [StringLength(120)] string Garage, [StringLength(1000)] string Note, Guid? BlockId);

public sealed record DueItem(Guid VehicleId, string VehicleName, string Plate, MaintenanceTask Task, MaintenanceDue Due);

public sealed record PaperDue(Guid VehicleId, string VehicleName, string Plate, VehicleDocumentKind? Kind, DateOnly ExpiresOn);

public sealed record WorkshopDto(IReadOnlyList<DueItem> Due, IReadOnlyList<PaperDue> Papers, IReadOnlyList<CalendarLine> Blocks, IReadOnlyList<DamageCaseDto> Damages);

public sealed record DamageUpdate([Required, StringLength(1000, MinimumLength = 1)] string Description, [Range(0, 1_000_000_000)] long? EstimateMillimes);

public sealed record DamageClose([Range(0, 1_000_000_000)] long RepairMillimes, [StringLength(120)] string Garage);

internal static class FleetEndpoints
{
    public static void MapFleet(this IEndpointRouteBuilder office, IEndpointRouteBuilder admin)
    {
        office.MapGet("/vehicles", List);
        office.MapGet("/vehicles/{id:guid}", Get);
        office.MapPost("/vehicles/{id:guid}/papers", AddPaper);
        office.MapPut("/vehicles/{id:guid}/plan/{task}", ChangePlan);
        office.MapPost("/vehicles/{id:guid}/maintenance", AddMaintenance);
        office.MapGet("/workshop", GetWorkshop);
        office.MapPut("/damages/{id:guid}", UpdateDamage);
        office.MapPost("/damages/{id:guid}/closing", CloseDamage);
        admin.MapPost("/vehicles", Add);
        admin.MapPut("/vehicles/{id:guid}", ChangeLook);
        admin.MapPost("/vehicles/{id:guid}/leave", Leave);
        admin.MapPut("/vehicles/{id:guid}/odometer", CorrectOdometer);
    }

    private static async Task<Ok<List<FleetVehicle>>> List(bool? gone, FleetlyDb db, CurrentAgency current, TimeProvider clock, CancellationToken ct) =>
        TypedResults.Ok(await ReadAsync(null, gone == true, db, current, clock, ct));

    private static async Task<List<FleetVehicle>> ReadAsync(
        Guid? only, bool gone, FleetlyDb db, CurrentAgency current, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var today = current.Value.LocalDay(now);
        var rows = await (from vehicle in db.Vehicles
                          where only == null ? gone || vehicle.Status == VehicleStatus.Active : vehicle.Id == only
                          join vehicleClass in db.Classes on vehicle.ClassId equals vehicleClass.Id
                          orderby vehicleClass.Rank, vehicle.Name, vehicle.Plate
                          select new { Vehicle = vehicle, ClassName = vehicleClass.Name }).ToListAsync(ct);
        var plans = (await db.MaintenancePlans.Where(plan => only == null || plan.VehicleId == only).ToListAsync(ct)).ToLookup(plan => plan.VehicleId);
        var onTheRoad = (await db.Reservations.Where(row => row.Status == ReservationStatus.InProgress).Select(row => row.VehicleId).ToListAsync(ct)).ToHashSet();
        var inWorkshop = (await db.Bookings.Where(line => line.Kind != BookingKind.Rental && line.ReleasedAt == null && line.StartsAt <= now && line.EndsAt > now)
            .Select(line => line.VehicleId).ToListAsync(ct)).ToHashSet();
        var damages = await db.DamageMarks.Where(mark => mark.RepairedAt == null).GroupBy(mark => mark.VehicleId)
            .Select(group => new { group.Key, Count = group.Count() }).ToDictionaryAsync(group => group.Key, group => group.Count, ct);
        return rows.ConvertAll(row =>
        {
            var vehicle = row.Vehicle;
            var worst = plans[vehicle.Id].Select(plan => MaintenanceRules.Due(plan, vehicle.OdometerKm, today).Level).DefaultIfEmpty(DueLevel.Fine).Max();
            var state = vehicle.Status != VehicleStatus.Active ? VehicleState.Gone
                : onTheRoad.Contains(vehicle.Id) ? VehicleState.OnTheRoad
                : inWorkshop.Contains(vehicle.Id) ? VehicleState.Workshop : VehicleState.Free;
            return new FleetVehicle(vehicle.Id, vehicle.Name, vehicle.Plate, vehicle.ClassId, row.ClassName, vehicle.Body, vehicle.Paint,
                vehicle.PhotoKey, vehicle.ModelYear, vehicle.Fuel,
                vehicle.Gearbox, vehicle.Seats, vehicle.FiscalPower, vehicle.OdometerKm, vehicle.FuelEighths, vehicle.FirstRegisteredOn,
                vehicle.OperationEndsOn, vehicle.PapersValidUntil, state, worst, damages.GetValueOrDefault(vehicle.Id));
        });
    }

    private static async Task<Ok<VehicleDetail>> Get(
        Guid id, FleetlyDb db, TenantSession session, CurrentAgency current, AgencyDirectory directory, TimeProvider clock, CancellationToken ct)
    {
        var vehicle = (await ReadAsync(id, true, db, current, clock, ct)).SingleOrDefault() ?? throw ApiException.NotFound("vehicle");
        var now = clock.GetUtcNow();
        var today = current.Value.LocalDay(now);
        var papers = await db.VehicleDocuments.Where(row => row.VehicleId == id && row.SupersededAt == null).OrderBy(row => row.ExpiresOn)
            .Select(row => new PaperDto(row.Kind, row.Reference, row.IssuedOn, row.ExpiresOn)).ToListAsync(ct);
        var inspection = papers.Find(paper => paper.Kind == VehicleDocumentKind.TechnicalInspection)?.IssuedOn;
        var plans = await db.MaintenancePlans.Where(row => row.VehicleId == id).ToListAsync(ct);
        return TypedResults.Ok(new VehicleDetail(vehicle, papers,
            VehicleLife.NextInspection(vehicle.FirstRegisteredOn, inspection, await directory.LegalRulesAsync(ct), today),
            [.. plans.Select(plan => new PlanDto(plan.Task, plan.EveryKm, plan.EveryMonths, plan.LastKm, plan.LastDoneOn,
                MaintenanceRules.Due(plan, vehicle.OdometerKm, today))).OrderByDescending(plan => plan.Due.Level).ThenBy(plan => plan.Due.RemainingDays ?? int.MaxValue)],
            await db.MaintenanceLogs.Where(row => row.VehicleId == id).OrderByDescending(row => row.DoneOn).Take(50)
                .Select(row => new MaintenanceLogDto(row.Task, row.DoneOn, row.OdometerKm, row.CostMillimes, row.Garage, row.Note)).ToListAsync(ct),
            await db.OpenMarksAsync(id, ct),
            await DamagesAsync(db, row => row.VehicleId == id, ct),
            await db.OfficeView(row => row.VehicleId == id && (row.Status == ReservationStatus.InProgress
                || (row.Status == ReservationStatus.Confirmed && row.EndsAt > now))).Take(20).ToListAsync(ct),
            session.MemberRole == MemberRole.Admin ? await MoneyAsync(id, db, ct) : null));
    }

    /// <summary>What the car brought in, without the taxes, and what it cost: for the administrator only.</summary>
    private static async Task<VehicleMoney> MoneyAsync(Guid id, FleetlyDb db, CancellationToken ct)
    {
        var revenue = await (from invoice in db.Invoices
                             join reservation in db.Reservations on invoice.ReservationId equals reservation.Id
                             where reservation.VehicleId == id
                             select invoice.Kind == InvoiceKind.CreditNote ? -invoice.NetMillimes : invoice.NetMillimes).SumAsync(ct);
        return new VehicleMoney(revenue, await db.Expenses.Where(row => row.VehicleId == id).SumAsync(row => row.AmountMillimes, ct),
            await db.Reservations.CountAsync(row => row.VehicleId == id && row.Status == ReservationStatus.Completed, ct));
    }

    private static async Task<Ok<Guid>> Add(
        NewVehicleRequest request, FleetlyDb db, TenantSession session, CurrentAgency current, AgencyDirectory directory, CatalogCache catalogs,
        AuditLog audit, LiveUpdates live, TimeProvider clock, CancellationToken ct)
    {
        var today = current.Value.LocalDay(clock.GetUtcNow());
        var rules = await directory.LegalRulesAsync(ct);
        VehicleLife.EnsureMayEnter(request.FiscalPower, request.FirstRegisteredOn, today, rules);
        if (!await db.Classes.AnyAsync(row => row.Id == request.ClassId, ct))
        {
            throw ApiException.NotFound("class");
        }

        var vehicle = new Vehicle
        {
            AgencyId = session.AgencyId,
            ClassId = request.ClassId,
            Name = request.Name.Trim(),
            Plate = request.Plate.Trim().ToUpperInvariant(),
            Body = request.Body,
            Paint = request.Paint,
            PhotoKey = request.PhotoKey,
            ModelYear = request.ModelYear,
            Fuel = request.Fuel,
            Gearbox = request.Gearbox,
            Seats = request.Seats,
            FiscalPower = request.FiscalPower,
            FirstRegisteredOn = request.FirstRegisteredOn,
            EnteredOn = today,
            OperationEndsOn = VehicleLife.OperationEnds(request.FiscalPower, request.FirstRegisteredOn, rules, today),
            OdometerKm = request.OdometerKm,
        };
        db.Vehicles.Add(vehicle);
        db.MaintenancePlans.AddRange(MaintenanceRules.DefaultPlan(vehicle, request.OdometerKm, today));
        audit.Write("vehicle.added", $"{vehicle.Name} {vehicle.Plate}");
        await db.SaveChangesAsync(ct);
        catalogs.ForgetAfterCommit(session);
        live.CalendarChangedAfterCommit(session);
        return TypedResults.Ok(vehicle.Id);
    }

    private static async Task<NoContent> ChangeLook(
        Guid id, VehicleLook request, FleetlyDb db, TenantSession session, CatalogCache catalogs, LiveUpdates live, AuditLog audit, CancellationToken ct)
    {
        var vehicle = await FindActiveAsync(id, db, ct);
        audit.Write("vehicle.changed", $"{request.Name.Trim()} {vehicle.Plate}", ("from", vehicle.Name));
        (vehicle.Name, vehicle.Paint, vehicle.PhotoKey, vehicle.ModelYear) = (request.Name.Trim(), request.Paint, request.PhotoKey, request.ModelYear);
        await db.SaveChangesAsync(ct);
        catalogs.ForgetAfterCommit(session);
        live.CalendarChangedAfterCommit(session);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> AddPaper(
        Guid id, PaperRequest request, FleetlyDb db, TenantSession session, CatalogCache catalogs, LiveUpdates live, AuditLog audit,
        TimeProvider clock, CancellationToken ct)
    {
        var vehicle = await FindActiveAsync(id, db, ct);
        if (request.ExpiresOn <= request.IssuedOn)
        {
            throw ApiException.Invalid("INVALID_PERIOD", "The paper expires before it is issued.");
        }

        var now = clock.GetUtcNow();
        await db.VehicleDocuments.Where(row => row.VehicleId == id && row.Kind == request.Kind && row.SupersededAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.SupersededAt, now), ct);
        db.VehicleDocuments.Add(new VehicleDocument
        {
            AgencyId = session.AgencyId,
            VehicleId = id,
            Kind = request.Kind,
            Reference = request.Reference.Trim(),
            IssuedOn = request.IssuedOn,
            ExpiresOn = request.ExpiresOn,
            CreatedAt = now,
        });
        var kind = request.Kind.ToString();
        await db.Alerts.Where(row => row.VehicleId == id && row.Kind == AlertKind.DocumentExpiry && row.ClosedAt == null && row.Subject.StartsWith(kind))
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.ClosedAt, now), ct);
        audit.Write("vehicle.paper", $"{vehicle.Name} {vehicle.Plate}", ("kind", kind), ("until", request.ExpiresOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        await db.SaveChangesAsync(ct);
        catalogs.ForgetAfterCommit(session);
        live.AlertsChangedAfterCommit(session);
        return TypedResults.NoContent();
    }

    /// <summary>Sold or retired. Refused while a customer still counts on this car.</summary>
    private static async Task<Ok<LeaveResult>> Leave(
        Guid id, LeaveRequest request, FleetlyDb db, TenantSession session, CurrentAgency current, AgencyDirectory directory, CatalogCache catalogs,
        LiveUpdates live, Rental.ReservationService reservations, AuditLog audit, TimeProvider clock, CancellationToken ct)
    {
        await reservations.LockVehiclesAsync([id], ct);
        await reservations.ExpireUnpaidAsync(id, ct);
        var vehicle = await db.Vehicles.AsTracking().SingleOrDefaultAsync(row => row.Id == id && row.Status == VehicleStatus.Active, ct)
            ?? throw ApiException.NotFound("vehicle");
        var waiting = await db.Reservations.CountAsync(row => row.VehicleId == id && (row.Status == ReservationStatus.PendingPayment
            || row.Status == ReservationStatus.Confirmed || row.Status == ReservationStatus.InProgress), ct);
        if (waiting > 0)
        {
            throw ApiException.Conflict("VEHICLE_HAS_RESERVATIONS", "Move the reservations of this car first.",
                new Dictionary<string, object?> { ["count"] = waiting });
        }

        var now = clock.GetUtcNow();
        var today = current.Value.LocalDay(now);
        vehicle.Leave(request.Status, today);
        await db.Bookings.Where(line => line.VehicleId == id && line.ReleasedAt == null && line.StartsAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(line => line.ReleasedAt, now), ct);
        await db.Alerts.Where(row => row.VehicleId == id && row.ClosedAt == null).ExecuteUpdateAsync(set => set.SetProperty(row => row.ClosedAt, now), ct);
        audit.Write("vehicle.left", $"{vehicle.Name} {vehicle.Plate}", ("status", request.Status.ToString()));
        await db.SaveChangesAsync(ct);
        catalogs.ForgetAfterCommit(session);
        live.CalendarChangedAfterCommit(session);
        return TypedResults.Ok(new LeaveResult(await db.Vehicles.CountAsync(row => row.Status == VehicleStatus.Active, ct),
            (await directory.LegalRulesAsync(ct)).On(LegalRuleCode.MinimumFleet, today)));
    }

    private static async Task<NoContent> CorrectOdometer(
        Guid id, OdometerRequest request, FleetlyDb db, TenantSession session, AuditLog audit, CancellationToken ct)
    {
        var vehicle = await FindActiveAsync(id, db, ct);
        audit.Write("vehicle.odometer", $"{vehicle.Name} {vehicle.Plate}", ("from", vehicle.OdometerKm.ToString(CultureInfo.InvariantCulture)),
            ("to", request.OdometerKm.ToString(CultureInfo.InvariantCulture)), ("reason", request.Reason.Trim()));
        vehicle.OdometerKm = request.OdometerKm;
        await session.AllowOdometerCorrectionAsync(ct);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> ChangePlan(Guid id, MaintenanceTask task, PlanRequest request, FleetlyDb db, CancellationToken ct)
    {
        if (request.EveryKm is null && request.EveryMonths is null)
        {
            throw ApiException.Invalid("INVALID_VALUE", "Give a distance, a duration, or both.");
        }

        var plan = await db.MaintenancePlans.AsTracking().SingleOrDefaultAsync(row => row.VehicleId == id && row.Task == task, ct)
            ?? throw ApiException.NotFound("plan");
        (plan.EveryKm, plan.EveryMonths) = (request.EveryKm, request.EveryMonths);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> AddMaintenance(
        Guid id, MaintenanceRequest request, FleetlyDb db, TenantSession session, CurrentAgency current, LiveUpdates live, AuditLog audit,
        TimeProvider clock, CancellationToken ct)
    {
        var vehicle = await FindActiveAsync(id, db, ct);
        var now = clock.GetUtcNow();
        if (request.DoneOn > current.Value.LocalDay(now))
        {
            throw ApiException.Invalid("INVALID_PERIOD", "The work cannot be in the future.");
        }

        var tasks = request.Tasks.Distinct().ToList();
        var plans = await db.MaintenancePlans.AsTracking().Where(row => row.VehicleId == id && tasks.Contains(row.Task)).ToListAsync(ct);
        if (plans.Count != tasks.Count)
        {
            throw ApiException.Invalid("TASK_NOT_FOR_THIS_CAR", "This work does not exist for this car.");
        }

        Guid? first = null;
        for (var i = 0; i < plans.Count; i++)
        {
            var log = new MaintenanceLog
            {
                AgencyId = session.AgencyId,
                VehicleId = id,
                Task = plans[i].Task.ToString(),
                DoneOn = request.DoneOn,
                OdometerKm = request.OdometerKm,
                CostMillimes = i == 0 ? request.CostMillimes : 0,
                Garage = request.Garage.Trim(),
                Note = request.Note.Trim(),
                CreatedAt = now, // one bill for all
            };
            first ??= log.Id;
            db.MaintenanceLogs.Add(log);
            if (request.DoneOn >= plans[i].LastDoneOn)
            {
                (plans[i].LastKm, plans[i].LastDoneOn) = (request.OdometerKm, request.DoneOn);
            }

            var name = plans[i].Task.ToString();
            await db.Alerts.Where(row => row.VehicleId == id && row.Kind == AlertKind.MaintenanceDue && row.ClosedAt == null && row.Subject.StartsWith(name))
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.ClosedAt, now), ct);
        }

        vehicle.OdometerKm = Math.Max(vehicle.OdometerKm, request.OdometerKm);
        if (request.CostMillimes > 0)
        {
            db.Expenses.Add(new Expense
            {
                AgencyId = session.AgencyId,
                VehicleId = id,
                MaintenanceLogId = first,
                Category = ExpenseCategory.Maintenance,
                AmountMillimes = request.CostMillimes,
                SpentOn = request.DoneOn,
                Note = string.Join(", ", tasks),
                CreatedBy = session.UserId,
                CreatedAt = now,
            });
        }

        if (request.BlockId is { } blockId && await db.Bookings.AsTracking().SingleOrDefaultAsync(row => row.Id == blockId && row.VehicleId == id
                && row.Kind == BookingKind.Maintenance && row.ReleasedAt == null, ct) is { } block)
        {
            CalendarEndpoints.Release(block, now);
        }

        audit.Write("vehicle.maintenance", $"{vehicle.Name} {vehicle.Plate}", ("tasks", string.Join(", ", tasks)));
        await db.SaveChangesAsync(ct);
        live.CalendarChangedAfterCommit(session);
        live.AlertsChangedAfterCommit(session);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<WorkshopDto>> GetWorkshop(FleetlyDb db, CurrentAgency current, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var today = current.Value.LocalDay(now);
        var vehicles = await db.Vehicles.Where(row => row.Status == VehicleStatus.Active).ToDictionaryAsync(row => row.Id, ct);
        var plans = await db.MaintenancePlans.ToListAsync(ct);
        var due = plans.Where(plan => vehicles.ContainsKey(plan.VehicleId))
            .Select(plan => (Plan: plan, Car: vehicles[plan.VehicleId], Due: MaintenanceRules.Due(plan, vehicles[plan.VehicleId].OdometerKm, today)))
            .Where(row => row.Due.Level != DueLevel.Fine).OrderByDescending(row => row.Due.Level).ThenBy(row => row.Due.RemainingKm ?? row.Due.RemainingDays * 50)
            .Select(row => new DueItem(row.Car.Id, row.Car.Name, row.Car.Plate, row.Plan.Task, row.Due)).ToList();
        var limit = today.AddDays(45);
        var documents = await db.VehicleDocuments.Where(row => row.SupersededAt == null && row.ExpiresOn <= limit).ToListAsync(ct);
        var papers = documents.Where(row => vehicles.ContainsKey(row.VehicleId))
            .Select(row => new PaperDue(row.VehicleId, vehicles[row.VehicleId].Name, vehicles[row.VehicleId].Plate, row.Kind, row.ExpiresOn))
            // The end of operation is a deadline like the others, without a paper to renew.
            .Concat(vehicles.Values.Where(car => car.OperationEndsOn <= today.AddDays(90)).Select(car => new PaperDue(car.Id, car.Name, car.Plate, null, car.OperationEndsOn)))
            .OrderBy(row => row.ExpiresOn).ToList();
        var blocks = await db.Bookings.Where(line => line.Kind != BookingKind.Rental && line.ReleasedAt == null && line.EndsAt > now).OrderBy(line => line.StartsAt)
            .Select(line => new CalendarLine(line.Id, line.VehicleId, line.Kind, line.StartsAt, line.EndsAt, null, null, null, null, null, line.Title)).ToListAsync(ct);
        return TypedResults.Ok(new WorkshopDto(due, papers, blocks, await DamagesAsync(db, row => row.Status != DamageCaseStatus.Closed, ct)));
    }

    private static Task<List<DamageCaseDto>> DamagesAsync(
        FleetlyDb db, System.Linq.Expressions.Expression<Func<DamageCase, bool>> filter, CancellationToken ct) =>
        (from damage in db.DamageCases.Where(filter)
         join vehicle in db.Vehicles on damage.VehicleId equals vehicle.Id
         join reservation in db.Reservations on damage.ReservationId equals (Guid?)reservation.Id into found
         from reservation in found.DefaultIfEmpty()
         orderby damage.OpenedAt descending
         select new DamageCaseDto(damage.Id, vehicle.Id, vehicle.Name, vehicle.Plate, damage.ReservationId, reservation == null ? null : reservation.Code,
             damage.Status, damage.Description, damage.EstimateMillimes, damage.ExcessMillimes, damage.ChargedMillimes, damage.RepairMillimes,
             damage.OpenedAt, damage.ClosedAt)).ToListAsync(ct);

    private static async Task<NoContent> UpdateDamage(Guid id, DamageUpdate request, FleetlyDb db, CancellationToken ct)
    {
        var damage = await db.DamageCases.AsTracking().SingleOrDefaultAsync(row => row.Id == id && row.Status != DamageCaseStatus.Closed, ct)
            ?? throw ApiException.NotFound("damage case");
        (damage.Description, damage.EstimateMillimes) = (request.Description.Trim(), request.EstimateMillimes);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    /// <summary>Repaired: the marks leave the drawing of the car, the bill becomes an expense and the car is free.</summary>
    private static async Task<NoContent> CloseDamage(
        Guid id, DamageClose request, FleetlyDb db, TenantSession session, CurrentAgency current, LiveUpdates live, AuditLog audit,
        TimeProvider clock, CancellationToken ct)
    {
        var damage = await db.DamageCases.AsTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw ApiException.NotFound("damage case");
        var now = clock.GetUtcNow();
        damage.Close(request.RepairMillimes, now);
        await db.DamageMarks.Where(row => row.DamageCaseId == id && row.RepairedAt == null).ExecuteUpdateAsync(set => set.SetProperty(row => row.RepairedAt, now), ct);
        if (damage.BookingId is { } blockId && await db.Bookings.AsTracking().SingleOrDefaultAsync(row => row.Id == blockId && row.ReleasedAt == null, ct) is { } block)
        {
            CalendarEndpoints.Release(block, now);
        }

        if (request.RepairMillimes > 0)
        {
            db.Expenses.Add(new Expense
            {
                AgencyId = session.AgencyId,
                VehicleId = damage.VehicleId,
                DamageCaseId = id,
                Category = ExpenseCategory.Repair,
                AmountMillimes = request.RepairMillimes,
                SpentOn = current.Value.LocalDay(now),
                Note = request.Garage.Trim(),
                CreatedBy = session.UserId,
                CreatedAt = now,
            });
        }

        audit.Write("damage.closed", id.ToString());
        await db.SaveChangesAsync(ct);
        live.CalendarChangedAfterCommit(session);
        return TypedResults.NoContent();
    }

    private static async Task<Vehicle> FindActiveAsync(Guid id, FleetlyDb db, CancellationToken ct) =>
        await db.Vehicles.AsTracking().SingleOrDefaultAsync(row => row.Id == id && row.Status == VehicleStatus.Active, ct) ?? throw ApiException.NotFound("vehicle");
}
