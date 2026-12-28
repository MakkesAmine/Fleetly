using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using Fleetly.Api.Modules.Storefront;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Fleet;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Office;

public sealed record InvoiceRow(
    Guid Id, string Number, InvoiceKind Kind, DateTimeOffset IssuedAt, string CustomerName, Guid ReservationId, string ReservationCode,
    long NetMillimes, long LevyMillimes, long VatMillimes, long StampMillimes, long TotalMillimes, Guid FileId);

public sealed record InvoiceTotals(long NetMillimes, long LevyMillimes, long VatMillimes, long StampMillimes, long TotalMillimes);

public sealed record InvoiceMonth(IReadOnlyList<InvoiceRow> Items, InvoiceTotals Totals);

public sealed record PricingRuleDto(Guid Id, string Name, DateOnly StartsOn, DateOnly EndsOn, int Weekdays, long DailyRateMillimes, int Priority);

public sealed record PricedClass(
    Guid Id, string Name, VehicleCategory Category, int Rank, long DailyRateMillimes, long DepositMillimes, int MinDriverAge, int MinLicenseYears,
    int Vehicles, IReadOnlyList<PricingRuleDto> Rules);

public sealed record ClassRequest(
    [Required, StringLength(60, MinimumLength = 1)] string Name, VehicleCategory Category, [Range(1, 100_000_000)] long DailyRateMillimes,
    [Range(0, 100_000_000)] long DepositMillimes, [Range(18, 99)] int MinDriverAge, [Range(0, 20)] int MinLicenseYears);

public sealed record PricingRuleRequest(
    [Required, StringLength(60, MinimumLength = 1)] string Name, DateOnly StartsOn, DateOnly EndsOn, [Range(1, 127)] int Weekdays,
    [Range(1, 100_000_000)] long DailyRateMillimes, [Range(1, 100)] int Priority);

public sealed record ExpenseDto(Guid Id, ExpenseCategory Category, long AmountMillimes, DateOnly SpentOn, string Note, Guid? VehicleId, string? VehicleName, bool Linked);

public sealed record ExpenseRequest(
    ExpenseCategory Category, [Range(1, 1_000_000_000)] long AmountMillimes, DateOnly SpentOn, [StringLength(300)] string Note, Guid? VehicleId);

public sealed record MonthFigures(string Month, long RevenueMillimes, long ExpensesMillimes);

public sealed record ClassOccupancy(string ClassName, int Vehicles, double Rate);

public sealed record CategoryTotal(ExpenseCategory Category, long AmountMillimes);

public sealed record VehicleFigures(Guid VehicleId, string Name, string Plate, long RevenueMillimes, long CostMillimes, double Occupancy);

public sealed record DashboardDto(
    string Month, long RevenueMillimes, long ExpensesMillimes, long LevyMillimes, long VatMillimes, int Rentals, double AverageDays, int Cancellations,
    double Occupancy, IReadOnlyList<MonthFigures> Year, IReadOnlyList<ClassOccupancy> Classes, IReadOnlyList<CategoryTotal> Expenses, IReadOnlyList<VehicleFigures> Vehicles);

internal static class MoneyEndpoints
{
    public static void MapMoney(this IEndpointRouteBuilder office, IEndpointRouteBuilder admin)
    {
        office.MapGet("/invoices", ListInvoices);
        office.MapGet("/classes", ListClasses);
        admin.MapGet("/register", ExportRegister);
        admin.MapPost("/classes", AddClass);
        admin.MapPut("/classes/{id:guid}", UpdateClass);
        admin.MapDelete("/classes/{id:guid}", DeleteClass);
        admin.MapPost("/classes/{id:guid}/rules", AddRule);
        admin.MapDelete("/rules/{id:guid}", DeleteRule);
        admin.MapGet("/expenses", ListExpenses);
        admin.MapPost("/expenses", AddExpense);
        admin.MapDelete("/expenses/{id:guid}", DeleteExpense);
        admin.MapGet("/dashboard", GetDashboard);
    }

    public static (DateTimeOffset From, DateTimeOffset To, DateOnly First) Month(Agency agency, string? month, DateTimeOffset now)
    {
        var today = agency.LocalDay(now);
        if (!DateOnly.TryParseExact($"{month}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first))
        {
            first = new DateOnly(today.Year, today.Month, 1);
        }

        return (agency.At(first, TimeOnly.MinValue), agency.At(first.AddMonths(1), TimeOnly.MinValue), first);
    }

    // ------------------------------------------------------------ invoices and register

    private static async Task<Ok<InvoiceMonth>> ListInvoices(string? month, FleetlyDb db, CurrentAgency current, TimeProvider clock, CancellationToken ct)
    {
        var (from, to, _) = Month(current.Value, month, clock.GetUtcNow());
        var rows = await (from invoice in db.Invoices
                          where invoice.IssuedAt >= @from && invoice.IssuedAt < to
                          join customer in db.Customers on invoice.CustomerId equals customer.Id
                          join reservation in db.Reservations on invoice.ReservationId equals reservation.Id
                          orderby invoice.IssuedAt descending, invoice.Number descending
                          select new InvoiceRow(invoice.Id, invoice.Number, invoice.Kind, invoice.IssuedAt, customer.FullName, reservation.Id, reservation.Code,
                              invoice.NetMillimes, invoice.LevyMillimes, invoice.VatMillimes, invoice.StampMillimes, invoice.TotalMillimes, invoice.PdfFileId)).ToListAsync(ct);
        long Sum(Func<InvoiceRow, long> amount) => rows.Sum(row => row.Kind == InvoiceKind.CreditNote ? -amount(row) : amount(row));
        return TypedResults.Ok(new InvoiceMonth(rows, new InvoiceTotals(Sum(row => row.NetMillimes), Sum(row => row.LevyMillimes),
            Sum(row => row.VatMillimes), Sum(row => row.StampMillimes), Sum(row => row.TotalMillimes))));
    }

    private sealed record RegisterRow(
        string Number, DateTimeOffset SignedAt, string FullName, string? LicenseNumber, string Address, string City, string Phone, string Plate, string Vehicle,
        DateTimeOffset StartsAt, DateTimeOffset EndsAt, DateTimeOffset? ReturnedAt, long TotalMillimes);

    /// <summary>The rentals of a period, for an authority or an accountant. Personal data: administrators only, and every export is journaled.</summary>
    private static async Task<FileContentHttpResult> ExportRegister(
        DateOnly from, DateOnly to, FleetlyDb db, CurrentAgency current, AuditLog audit, CancellationToken ct)
    {
        if (to < from || to > from.AddYears(1))
        {
            throw ApiException.Invalid("INVALID_PERIOD", "One year at most.");
        }

        var agency = current.Value;
        var start = agency.At(from, TimeOnly.MinValue);
        var end = agency.At(to.AddDays(1), TimeOnly.MinValue);
        var rows = await (from contract in db.Contracts
                          where contract.SignedAt >= start && contract.SignedAt < end
                          join reservation in db.Reservations on contract.ReservationId equals reservation.Id
                          join customer in db.Customers on reservation.CustomerId equals customer.Id
                          join vehicle in db.Vehicles on reservation.VehicleId equals vehicle.Id
                          orderby contract.SignedAt
                          select new RegisterRow(contract.Number!, contract.SignedAt!.Value, customer.FullName, customer.LicenseNumber, customer.Address, customer.City,
                              customer.Phone, vehicle.Plate, vehicle.Name, reservation.StartsAt, reservation.EndsAt, contract.ClosedAt, reservation.TotalMillimes)).ToListAsync(ct);

        var zone = agency.Zone();
        string Local(DateTimeOffset? at) => at is { } value ? TimeZoneInfo.ConvertTime(value, zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "";
        var csv = new StringBuilder("Contrat;Signé le;Client;Permis;Adresse;Ville;Téléphone;Immatriculation;Voiture;Départ;Retour prévu;Clos le;Montant (DT)\r\n");
        foreach (var row in rows)
        {
            csv.AppendJoin(';', new[]
            {
                row.Number, Local(row.SignedAt), row.FullName, row.LicenseNumber ?? "", row.Address, row.City, row.Phone, row.Plate, row.Vehicle,
                Local(row.StartsAt), Local(row.EndsAt), Local(row.ReturnedAt), (row.TotalMillimes / 1000m).ToString("0.000", CultureInfo.GetCultureInfo("fr-FR")),
            }.Select(CsvCell)).Append("\r\n");
        }

        audit.Write("register.exported", $"{from:yyyy-MM-dd} – {to:yyyy-MM-dd}", ("rows", rows.Count.ToString(CultureInfo.InvariantCulture)));
        await db.SaveChangesAsync(ct);
        // The mark at the beginning tells Excel that the file is in UTF-8.
        return TypedResults.File([.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(csv.ToString())], "text/csv", $"registre-{from:yyyyMMdd}-{to:yyyyMMdd}.csv");
    }

    /// <summary>A name that starts with "=" would be run as a formula by a spreadsheet: an apostrophe makes it plain text.</summary>
    public static string CsvCell(string value)
    {
        var safe = value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + value : value;
        return safe.AsSpan().ContainsAny(";\"\r\n") ? $"\"{safe.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : safe;
    }

    // ------------------------------------------------------------ prices

    private static async Task<Ok<List<PricedClass>>> ListClasses(FleetlyDb db, CancellationToken ct)
    {
        var rules = (await db.PricingRules.OrderBy(row => row.StartsOn).ToListAsync(ct)).ToLookup(row => row.ClassId);
        var counts = await db.Vehicles.Where(row => row.Status == VehicleStatus.Active).GroupBy(row => row.ClassId)
            .Select(group => new { group.Key, Count = group.Count() }).ToDictionaryAsync(group => group.Key, group => group.Count, ct);
        return TypedResults.Ok((await db.Classes.OrderBy(row => row.Rank).ToListAsync(ct)).ConvertAll(row => new PricedClass(row.Id, row.Name, row.Category, row.Rank,
            row.DailyRateMillimes, row.DepositMillimes, row.MinDriverAge, row.MinLicenseYears, counts.GetValueOrDefault(row.Id),
            [.. rules[row.Id].Select(rule => new PricingRuleDto(rule.Id, rule.Name, rule.StartsOn, rule.EndsOn, rule.Weekdays, rule.DailyRateMillimes, rule.Priority))])));
    }

    private static async Task<Ok<Guid>> AddClass(
        ClassRequest request, FleetlyDb db, TenantSession session, CatalogCache catalogs, AuditLog audit, CancellationToken ct)
    {
        // The rank says what counts as an upgrade: a new category is above the others.
        var row = new VehicleClass
        {
            AgencyId = session.AgencyId,
            Name = request.Name.Trim(),
            Category = request.Category,
            Rank = Math.Min(100, (await db.Classes.MaxAsync(other => (int?)other.Rank, ct) ?? 0) + 1),
            DailyRateMillimes = request.DailyRateMillimes,
            DepositMillimes = request.DepositMillimes,
            MinDriverAge = request.MinDriverAge,
            MinLicenseYears = request.MinLicenseYears,
        };
        db.Classes.Add(row);
        audit.Write("price.class_added", row.Name, ("rate", Text(row.DailyRateMillimes)));
        await db.SaveChangesAsync(ct);
        catalogs.ForgetAfterCommit(session);
        return TypedResults.Ok(row.Id);
    }

    /// <summary>Only a category that never had a car: the past rentals keep theirs.</summary>
    private static async Task<NoContent> DeleteClass(
        Guid id, FleetlyDb db, TenantSession session, CatalogCache catalogs, AuditLog audit, CancellationToken ct)
    {
        var row = await db.Classes.AsTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw ApiException.NotFound("class");
        if (await db.Vehicles.AnyAsync(vehicle => vehicle.ClassId == id, ct) || await db.Reservations.AnyAsync(reservation => reservation.PromisedClassId == id, ct))
        {
            throw new ApiException(StatusCodes.Status409Conflict, "CLASS_IN_USE", "Cars or rentals use this category.");
        }

        db.Classes.Remove(row);
        audit.Write("price.class_removed", row.Name);
        await db.SaveChangesAsync(ct);
        catalogs.ForgetAfterCommit(session);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> UpdateClass(
        Guid id, ClassRequest request, FleetlyDb db, TenantSession session, CatalogCache catalogs, AuditLog audit, CancellationToken ct)
    {
        var row = await db.Classes.AsTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw ApiException.NotFound("class");
        audit.Write("price.changed", row.Name, ("from", Text(row.DailyRateMillimes)), ("to", Text(request.DailyRateMillimes)));
        (row.Name, row.Category, row.DailyRateMillimes, row.DepositMillimes, row.MinDriverAge, row.MinLicenseYears) =
            (request.Name.Trim(), request.Category, request.DailyRateMillimes, request.DepositMillimes, request.MinDriverAge, request.MinLicenseYears);
        await db.SaveChangesAsync(ct);
        catalogs.ForgetAfterCommit(session);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<Guid>> AddRule(
        Guid id, PricingRuleRequest request, FleetlyDb db, TenantSession session, CatalogCache catalogs, AuditLog audit, CancellationToken ct)
    {
        if (request.EndsOn < request.StartsOn)
        {
            throw ApiException.Invalid("INVALID_PERIOD", "The end is before the beginning.");
        }

        var vehicleClass = await db.Classes.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw ApiException.NotFound("class");
        var rule = new PricingRule
        {
            AgencyId = session.AgencyId,
            ClassId = id,
            Name = request.Name.Trim(),
            StartsOn = request.StartsOn,
            EndsOn = request.EndsOn,
            Weekdays = request.Weekdays,
            DailyRateMillimes = request.DailyRateMillimes,
            Priority = request.Priority,
        };
        db.PricingRules.Add(rule);
        audit.Write("price.rule", vehicleClass.Name, ("name", rule.Name), ("rate", Text(rule.DailyRateMillimes)));
        await db.SaveChangesAsync(ct);
        catalogs.ForgetAfterCommit(session);
        return TypedResults.Ok(rule.Id);
    }

    private static async Task<NoContent> DeleteRule(
        Guid id, FleetlyDb db, TenantSession session, CatalogCache catalogs, AuditLog audit, CancellationToken ct)
    {
        var rule = await db.PricingRules.AsTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw ApiException.NotFound("rule");
        db.PricingRules.Remove(rule);
        audit.Write("price.rule_removed", rule.Name);
        await db.SaveChangesAsync(ct);
        catalogs.ForgetAfterCommit(session);
        return TypedResults.NoContent();
    }

    // ------------------------------------------------------------ expenses

    private static async Task<Ok<List<ExpenseDto>>> ListExpenses(string? month, FleetlyDb db, CurrentAgency current, TimeProvider clock, CancellationToken ct)
    {
        var first = Month(current.Value, month, clock.GetUtcNow()).First;
        var next = first.AddMonths(1);
        return TypedResults.Ok(await (from expense in db.Expenses
                                      where expense.SpentOn >= first && expense.SpentOn < next
                                      join vehicle in db.Vehicles on expense.VehicleId equals (Guid?)vehicle.Id into found
                                      from vehicle in found.DefaultIfEmpty()
                                      orderby expense.SpentOn descending, expense.CreatedAt descending
                                      select new ExpenseDto(expense.Id, expense.Category, expense.AmountMillimes, expense.SpentOn, expense.Note, expense.VehicleId,
                                          vehicle == null ? null : vehicle.Name + " " + vehicle.Plate, expense.MaintenanceLogId != null || expense.DamageCaseId != null)).ToListAsync(ct));
    }

    private static async Task<Ok<Guid>> AddExpense(ExpenseRequest request, FleetlyDb db, TenantSession session, TimeProvider clock, CancellationToken ct)
    {
        if (request.VehicleId is { } vehicleId && !await db.Vehicles.AnyAsync(row => row.Id == vehicleId, ct))
        {
            throw ApiException.NotFound("vehicle");
        }

        var expense = new Expense
        {
            AgencyId = session.AgencyId,
            VehicleId = request.VehicleId,
            Category = request.Category,
            AmountMillimes = request.AmountMillimes,
            SpentOn = request.SpentOn,
            Note = request.Note.Trim(),
            CreatedBy = session.UserId,
            CreatedAt = clock.GetUtcNow(),
        };
        db.Expenses.Add(expense);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(expense.Id);
    }

    private static async Task<NoContent> DeleteExpense(Guid id, FleetlyDb db, AuditLog audit, CancellationToken ct)
    {
        // The cost of a repair or of a service follows its own record.
        var expense = await db.Expenses.AsTracking().SingleOrDefaultAsync(row => row.Id == id && row.MaintenanceLogId == null && row.DamageCaseId == null, ct)
            ?? throw ApiException.NotFound("expense");
        db.Expenses.Remove(expense);
        audit.Write("expense.removed", expense.Category.ToString(), ("amount", Text(expense.AmountMillimes)));
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    // ------------------------------------------------------------ dashboard

    private sealed record MonthSum(string Month, long Net, long Levy, long Vat);

    private sealed record MonthCost(string Month, long Amount);

    private sealed record VehicleTime(Guid VehicleId, string Name, string Plate, string ClassName, int Rank, double RentedHours, double AvailableHours, long Revenue, long Cost);

    private static async Task<Ok<DashboardDto>> GetDashboard(string? month, FleetlyDb db, CurrentAgency current, TimeProvider clock, CancellationToken ct)
    {
        var agency = current.Value;
        var now = clock.GetUtcNow();
        var (start, end, first) = Month(agency, month, now);
        var until = end < now ? end : now > start ? now : end; // a month in progress is measured up to now
        var yearStart = agency.At(first.AddMonths(-11), TimeOnly.MinValue);
        var (from, to, stop, year, zone) = (start.UtcDateTime, end.UtcDateTime, until.UtcDateTime, yearStart.UtcDateTime, agency.TimeZone);
        var (firstDay, nextMonth, yearFirst) = (first, first.AddMonths(1), first.AddMonths(-11));

        var invoiced = await db.Database.SqlQuery<MonthSum>($"""
            SELECT to_char(issued_at AT TIME ZONE {zone}, 'YYYY-MM') AS "Month",
              sum(CASE kind WHEN 'CreditNote' THEN -net_millimes ELSE net_millimes END)::bigint AS "Net",
              sum(CASE kind WHEN 'CreditNote' THEN -levy_millimes ELSE levy_millimes END)::bigint AS "Levy",
              sum(CASE kind WHEN 'CreditNote' THEN -vat_millimes ELSE vat_millimes END)::bigint AS "Vat"
            FROM fleetly.invoice WHERE agency_id = {agency.Id} AND issued_at >= {year} AND issued_at < {to} GROUP BY 1
            """).ToDictionaryAsync(row => row.Month, ct);
        var spent = await db.Database.SqlQuery<MonthCost>($"""
            SELECT to_char(spent_on, 'YYYY-MM') AS "Month", sum(amount_millimes)::bigint AS "Amount"
            FROM fleetly.expense WHERE agency_id = {agency.Id} AND spent_on >= {yearFirst} AND spent_on < {nextMonth} GROUP BY 1
            """).ToDictionaryAsync(row => row.Month, row => row.Amount, ct);
        var categories = await db.Expenses.Where(row => row.SpentOn >= firstDay && row.SpentOn < nextMonth).GroupBy(row => row.Category)
            .Select(group => new { group.Key, Amount = group.Sum(row => row.AmountMillimes) }).ToListAsync(ct);

        // Rented hours without the preparation, over the hours each car was in the fleet.
        var vehicles = await db.Database.SqlQuery<VehicleTime>($"""
            SELECT v.id AS "VehicleId", v.name AS "Name", v.plate AS "Plate", c.name AS "ClassName", c.rank AS "Rank",
              coalesce(t.hours, 0)::float8 AS "RentedHours",
              greatest(0, extract(epoch FROM least({stop}, coalesce(v.left_on::timestamptz, {stop})) - greatest({from}, v.entered_on::timestamptz)) / 3600)::float8 AS "AvailableHours",
              coalesce(m.net, 0)::bigint AS "Revenue", coalesce(e.cost, 0)::bigint AS "Cost"
            FROM fleetly.vehicle v JOIN fleetly.vehicle_class c ON c.agency_id = v.agency_id AND c.id = v.class_id
            LEFT JOIN LATERAL (SELECT sum(extract(epoch FROM least(b.ends_at, r.ends_at, {stop}) - greatest(b.starts_at, {from})) / 3600) AS hours
              FROM fleetly.vehicle_booking b JOIN fleetly.reservation r ON r.agency_id = b.agency_id AND r.id = b.reservation_id
              WHERE b.agency_id = v.agency_id AND b.vehicle_id = v.id AND b.released_at IS NULL AND b.ends_at > {from} AND b.starts_at < {stop}
                AND least(b.ends_at, r.ends_at) > greatest(b.starts_at, {from}) AND r.status IN ('Confirmed', 'InProgress', 'Completed')) t ON true
            LEFT JOIN LATERAL (SELECT sum(CASE i.kind WHEN 'CreditNote' THEN -i.net_millimes ELSE i.net_millimes END) AS net
              FROM fleetly.reservation r JOIN fleetly.invoice i ON i.agency_id = r.agency_id AND i.reservation_id = r.id
              WHERE r.agency_id = v.agency_id AND r.vehicle_id = v.id AND i.issued_at >= {from} AND i.issued_at < {to}) m ON true
            LEFT JOIN LATERAL (SELECT sum(x.amount_millimes) AS cost FROM fleetly.expense x
              WHERE x.agency_id = v.agency_id AND x.vehicle_id = v.id AND x.spent_on >= {firstDay} AND x.spent_on < {nextMonth}) e ON true
            WHERE v.agency_id = {agency.Id} AND (v.left_on IS NULL OR v.left_on >= {firstDay})
            """).ToListAsync(ct);

        var rentals = await db.Reservations.Where(row => row.StartsAt >= start && row.StartsAt < end
                && (row.Status == ReservationStatus.Confirmed || row.Status == ReservationStatus.InProgress || row.Status == ReservationStatus.Completed))
            .GroupBy(_ => 1).Select(group => new { Count = group.Count(), Days = group.Average(row => (double)row.BilledDays) }).SingleOrDefaultAsync(ct);
        var cancellations = await db.Reservations.CountAsync(row => row.CancelledAt >= start && row.CancelledAt < end, ct);

        static double Rate(double part, double whole) => whole <= 0 ? 0 : Math.Round(Math.Min(1, part / whole), 4);
        var key = first.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var thisMonth = invoiced.GetValueOrDefault(key);
        return TypedResults.Ok(new DashboardDto(key, thisMonth?.Net ?? 0, spent.GetValueOrDefault(key), thisMonth?.Levy ?? 0, thisMonth?.Vat ?? 0,
            rentals?.Count ?? 0, Math.Round(rentals?.Days ?? 0, 1), cancellations,
            Rate(vehicles.Sum(row => row.RentedHours), vehicles.Sum(row => row.AvailableHours)),
            [.. Enumerable.Range(0, 12).Select(i => first.AddMonths(i - 11).ToString("yyyy-MM", CultureInfo.InvariantCulture))
                .Select(name => new MonthFigures(name, invoiced.GetValueOrDefault(name)?.Net ?? 0, spent.GetValueOrDefault(name)))],
            [.. vehicles.GroupBy(row => (row.Rank, row.ClassName)).OrderBy(group => group.Key.Rank)
                .Select(group => new ClassOccupancy(group.Key.ClassName, group.Count(), Rate(group.Sum(row => row.RentedHours), group.Sum(row => row.AvailableHours))))],
            [.. categories.OrderByDescending(row => row.Amount).Select(row => new CategoryTotal(row.Key, row.Amount))],
            [.. vehicles.OrderByDescending(row => row.Revenue - row.Cost)
                .Select(row => new VehicleFigures(row.VehicleId, row.Name, row.Plate, row.Revenue, row.Cost, Rate(row.RentedHours, row.AvailableHours)))]));
    }

    private static string Text(long millimes) => millimes.ToString(CultureInfo.InvariantCulture);
}
