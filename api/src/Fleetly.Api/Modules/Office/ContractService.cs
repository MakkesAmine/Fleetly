using System.Buffers.Text;
using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Fleetly.Api.Modules.Accounts;
using Fleetly.Api.Modules.Payments;
using Fleetly.Api.Modules.Rental;
using Fleetly.Api.Modules.Tracking;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Booking;
using Fleetly.Domain.Contracts;
using Fleetly.Domain.Fleet;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Documents;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Office;

public sealed record DriverIdentityInput(Guid DriverId, [Required] IdentityInput Document);

public sealed record ContractFormInput(
    [Required, StringLength(160, MinimumLength = 2)] string PickupPlace, [Required, StringLength(160, MinimumLength = 2)] string ReturnPlace,
    [Required(AllowEmptyStrings = true), StringLength(200)] string LocalAddress, DepositMethod DepositMethod,
    [Required, MaxLength(20)] IReadOnlyList<CarEquipment> Equipment, [Required(AllowEmptyStrings = true), StringLength(1000)] string SpecialTerms);

/// <summary>What the employee completes with the customer in front of them, before the signature.</summary>
public sealed record ContractFillRequest(
    [Required, StringLength(40, MinimumLength = 3)] string Phone, [Required, StringLength(200, MinimumLength = 1)] string Address,
    [Required, StringLength(80, MinimumLength = 1)] string City, [Required, MaxLength(4)] IReadOnlyList<DriverIdentityInput> Drivers,
    [Required] ContractFormInput Form);

/// <summary>The path is shown once: only the fingerprint of its secret is kept.</summary>
public sealed record ContractLinkCreated(string Path, DateTimeOffset ExpiresAt);

/// <summary>What the link shows before the PDF is opened.</summary>
public sealed record SharedContract(
    string AgencyName, string AgencyPhone, string AgencyEmail, string ReservationCode, ContractStatus Status, string? Number, string DriverName,
    ReservationCar Car, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string PickupPlace, string ReturnPlace, long TotalMillimes,
    long DepositMillimes, DateTimeOffset ExpiresAt);

/// <summary>The contract before its signature: filled in, printed as a draft, sent as a link.</summary>
internal sealed class ContractService(
    FleetlyDb db, TenantSession session, ReservationService reservations, LiveUpdates live, AuditLog audit, TimeProvider clock)
{
    private static readonly TimeSpan LinkAfterReturn = TimeSpan.FromDays(7);

    public async Task FillAsync(Guid id, ContractFillRequest request, CancellationToken ct)
    {
        var reservation = await reservations.LockAsync(id, ct);
        var contract = await db.Contracts.AsTracking().SingleOrDefaultAsync(row => row.ReservationId == id, ct) ?? throw ApiException.NotFound("contract");
        if (contract.Status != ContractStatus.Draft)
        {
            throw ApiException.Conflict("DOCUMENT_FROZEN", "The contract is signed.");
        }

        var form = request.Form;
        contract.Fill(new ContractForm(form.PickupPlace.Trim(), form.ReturnPlace.Trim(), form.LocalAddress.Trim(), form.DepositMethod,
            [.. form.Equipment.Distinct().Order()], form.SpecialTerms.Trim()));

        var customer = await db.Customers.AsTracking().SingleAsync(row => row.Id == reservation.CustomerId, ct);
        (customer.Phone, customer.Address, customer.City) = (request.Phone.Trim(), request.Address.Trim(), request.City.Trim());
        var drivers = await db.Drivers.AsTracking().Where(row => row.ReservationId == id).ToListAsync(ct);
        foreach (var input in request.Drivers)
        {
            var driver = drivers.Find(row => row.Id == input.DriverId) ?? throw ApiException.NotFound("driver");
            driver.Identify(input.Document.Checked());
            if (driver.IsMain)
            {
                customer.Identify(driver.Document());
            }
        }

        audit.Write("contract.filled", reservation.Code);
        await db.SaveChangesAsync(ct);
        live.CalendarChangedAfterCommit(session);
    }

    /// <summary>The signed contract as it was stored, or the draft as it would be signed now.</summary>
    public async Task<byte[]> PdfAsync(Agency agency, Guid id, CancellationToken ct)
    {
        var reservation = await db.Reservations.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw ApiException.NotFound("reservation");
        var contract = await db.Contracts.SingleOrDefaultAsync(row => row.ReservationId == id && row.Status != ContractStatus.Void, ct)
            ?? throw ApiException.NotFound("contract");
        if (contract.PdfFileId is { } file)
        {
            return await db.Files.Where(row => row.Id == file).Select(row => row.Bytes).SingleAsync(ct);
        }

        var vehicle = await db.Vehicles.SingleAsync(row => row.Id == reservation.VehicleId, ct);
        var customer = await db.Customers.SingleAsync(row => row.Id == reservation.CustomerId, ct);
        var terms = await db.Terms.OrderByDescending(row => row.Version).FirstAsync(ct);
        var marks = await db.OpenMarksAsync(vehicle.Id, ct);
        var content = new ContractContent("", reservation.Code, reservation.Locale, agency.TimeZone, agency.Snapshot(), customer.Snapshot(),
            await DriversAsync(id, ct), vehicle.Snapshot(), reservation.StartsAt, reservation.EndsAt, reservation.Quote, reservation.DepositMillimes,
            contract.Form ?? ContractForm.Default(agency, vehicle.Fuel),
            new DepartureSnapshot(reservation.StartsAt, vehicle.OdometerKm, vehicle.FuelEighths, marks.ToSnapshots(), ""),
            terms.Version, terms.BodyIn(reservation.Locale), clock.GetUtcNow(), SignatureMethod.Paper, "", (await db.AccountAsync(id, ct)).ReceivedMillimes);
        return PdfDocuments.Contract(content, null, draft: true);
    }

    /// <summary>One link at a time: a new one closes the others.</summary>
    public async Task<ContractLinkCreated> SendAsync(Agency agency, Guid id, CancellationToken ct)
    {
        var reservation = await reservations.LockAsync(id, ct);
        if (!await db.Contracts.AnyAsync(row => row.ReservationId == id && row.Status != ContractStatus.Void, ct))
        {
            throw ApiException.NotFound("contract");
        }

        var now = clock.GetUtcNow();
        await db.ContractLinks.Where(row => row.ReservationId == id && row.ExpiresAt > now).ExecuteUpdateAsync(set => set.SetProperty(row => row.ExpiresAt, now), ct);
        var secret = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var link = new ContractLink
        {
            AgencyId = agency.Id,
            ReservationId = id,
            TokenHash = AccountEndpoints.Hash(secret),
            ExpiresAt = (reservation.EndsAt > now ? reservation.EndsAt : now) + LinkAfterReturn,
            CreatedBy = session.UserId,
            CreatedAt = now,
        };
        db.ContractLinks.Add(link);
        var path = $"/a/{agency.Slug}/contract/{secret}";
        reservations.Tell(reservation, CustomerMessageKind.ContractSent, new Uri(path, UriKind.Relative));
        audit.Write("contract.sent", reservation.Code);
        await db.SaveChangesAsync(ct);
        return new ContractLinkCreated(path, link.ExpiresAt);
    }

    public async Task<SharedContract> OpenLinkAsync(Agency agency, string secret, CancellationToken ct)
    {
        var link = await FindLinkAsync(secret, ct);
        if (link.OpenedAt is null)
        {
            var now = clock.GetUtcNow();
            await db.ContractLinks.Where(row => row.Id == link.Id).ExecuteUpdateAsync(set => set.SetProperty(row => row.OpenedAt, now), ct);
        }

        var reservation = await db.Reservations.SingleAsync(row => row.Id == link.ReservationId, ct);
        var contract = await db.Contracts.SingleOrDefaultAsync(row => row.ReservationId == reservation.Id && row.Status != ContractStatus.Void, ct)
            ?? throw ApiException.NotFound("contract");
        var vehicle = await db.Vehicles.SingleAsync(row => row.Id == reservation.VehicleId, ct);
        var className = await db.Classes.Where(row => row.Id == vehicle.ClassId).Select(row => row.Name).SingleAsync(ct);
        var driver = await db.Drivers.Where(row => row.ReservationId == reservation.Id && row.IsMain).Select(row => row.FullName).SingleAsync(ct);
        var form = contract.Form ?? ContractForm.Default(agency, vehicle.Fuel);
        return new SharedContract(agency.Name, agency.Phone, agency.Email, reservation.Code, contract.Status, contract.Number, driver,
            new ReservationCar(vehicle.Name, vehicle.Body, vehicle.Paint, vehicle.PhotoKey, vehicle.ModelYear, vehicle.Fuel, vehicle.Gearbox, vehicle.Seats,
                className, vehicle.Plate),
            reservation.StartsAt, reservation.EndsAt, form.PickupPlace, form.ReturnPlace, reservation.TotalMillimes, reservation.DepositMillimes, link.ExpiresAt);
    }

    public async Task<byte[]> LinkPdfAsync(Agency agency, string secret, CancellationToken ct) =>
        await PdfAsync(agency, (await FindLinkAsync(secret, ct)).ReservationId, ct);

    public async Task<IReadOnlyList<DriverSnapshot>> DriversAsync(Guid reservationId, CancellationToken ct) =>
        [.. (await db.Drivers.Where(row => row.ReservationId == reservationId).OrderByDescending(row => row.IsMain).ThenBy(row => row.FullName).ToListAsync(ct))
            .Select(row => row.Snapshot())];

    private async Task<ContractLink> FindLinkAsync(string secret, CancellationToken ct)
    {
        var (hash, now) = (AccountEndpoints.Hash(secret), clock.GetUtcNow());
        return await db.ContractLinks.SingleOrDefaultAsync(row => row.TokenHash == hash && row.ExpiresAt > now, ct)
            ?? throw ApiException.NotFound("link");
    }
}

internal static class ContractSnapshots
{
    public static DriverSnapshot Snapshot(this ContractDriver driver) =>
        new(driver.FullName, driver.BirthDate, driver.LicenseNumber, driver.LicenseIssuedOn, driver.IsMain, driver.Document());

    public static VehicleSnapshot Snapshot(this Vehicle vehicle) =>
        new(vehicle.Name, vehicle.Plate, vehicle.Fuel, vehicle.Gearbox, vehicle.Seats, vehicle.ModelYear);

    public static IReadOnlyList<DamageSnapshot> ToSnapshots(this IEnumerable<MarkDto> marks) =>
        [.. marks.Select(mark => new DamageSnapshot(mark.Kind, mark.Zone, mark.X, mark.Y))];
}
