using System.ComponentModel.DataAnnotations;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Contracts;
using Fleetly.Infrastructure.Documents;
using Fleetly.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Office;

internal static class RentalEndpoints
{
    public static void MapRentals(this IEndpointRouteBuilder office)
    {
        var rental = office.MapGroup("/reservations/{id:guid}");
        rental.MapContract();
        rental.MapPost("/departure", Depart);
        rental.MapGet("/return", PreviewReturn);
        rental.MapPost("/return", Return);
        rental.MapGet("/extension", PreviewExtension);
        rental.MapPost("/extension", Extend);
        rental.MapGet("/substitutes", Substitutes);
        rental.MapPost("/substitution", Substitute);
        rental.MapPost("/drivers", AddDriver);
        rental.MapDelete("/drivers/{driverId:guid}", RemoveDriver);
        // The antiforgery token is checked by the filter of the group, like everywhere else.
        rental.MapPost("/photos", AddPhoto).DisableAntiforgery();
        office.MapGet("/files/{fileId:guid}", Download);
    }

    private static async Task<Ok<OfficeReservationDetail>> Depart(
        Guid id, DepartureRequest request, CurrentAgency current, RentalService rentals, FleetlyDb db, TimeProvider clock, CancellationToken ct)
    {
        await rentals.DepartAsync(current.Value, id, request, ct);
        return TypedResults.Ok(await CalendarEndpoints.DetailAsync(id, db, clock, ct));
    }

    private static async Task<Ok<ReturnPreview>> PreviewReturn(
        Guid id, [Range(0, 2_000_000)] int odometerKm, [Range(0, 8)] int fuelEighths, CurrentAgency current, RentalService rentals, CancellationToken ct) =>
        TypedResults.Ok(await rentals.PreviewReturnAsync(current.Value, id, odometerKm, fuelEighths, ct));

    private static async Task<Ok<ReturnResult>> Return(
        Guid id, ReturnRequest request, CurrentAgency current, RentalService rentals, CancellationToken ct) =>
        TypedResults.Ok(await rentals.ReturnAsync(current.Value, id, request, ct));

    private static async Task<Ok<ExtensionPreview>> PreviewExtension(
        Guid id, DateTimeOffset newEnd, CurrentAgency current, RentalService rentals, CancellationToken ct) =>
        TypedResults.Ok(await rentals.PreviewExtensionAsync(current.Value, id, newEnd, ct));

    private static async Task<Ok<OfficeReservationDetail>> Extend(
        Guid id, ExtensionRequest request, CurrentAgency current, RentalService rentals, FleetlyDb db, TimeProvider clock, CancellationToken ct)
    {
        await rentals.ExtendAsync(current.Value, id, request, ct);
        return TypedResults.Ok(await CalendarEndpoints.DetailAsync(id, db, clock, ct));
    }

    private static async Task<Ok<IReadOnlyList<ReplacementOption>>> Substitutes(
        Guid id, CurrentAgency current, ConflictService conflicts, FleetlyDb db, TimeProvider clock, CancellationToken ct)
    {
        var reservation = await db.Reservations.SingleOrDefaultAsync(row => row.Id == id && row.Status == ReservationStatus.InProgress, ct)
            ?? throw ApiException.NotFound("reservation");
        return TypedResults.Ok(await conflicts.SubstitutesAsync(current.Value, reservation, clock.GetUtcNow(), ct));
    }

    private static async Task<Ok<OfficeReservationDetail>> Substitute(
        Guid id, SubstitutionRequest request, CurrentAgency current, RentalService rentals, FleetlyDb db, TimeProvider clock, CancellationToken ct)
    {
        await rentals.SubstituteAsync(current.Value, id, request, ct);
        return TypedResults.Ok(await CalendarEndpoints.DetailAsync(id, db, clock, ct));
    }

    private static async Task<Ok<OfficeReservationDetail>> AddDriver(
        Guid id, AddDriverRequest request, CurrentAgency current, RentalService rentals, FleetlyDb db, TimeProvider clock, CancellationToken ct)
    {
        await rentals.AddDriverAsync(current.Value, id, request, ct);
        return TypedResults.Ok(await CalendarEndpoints.DetailAsync(id, db, clock, ct));
    }

    private static async Task<NoContent> RemoveDriver(Guid id, Guid driverId, RentalService rentals, CancellationToken ct)
    {
        await rentals.RemoveDriverAsync(id, driverId, ct);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<Guid>> AddPhoto(Guid id, IFormFile file, FleetlyDb db, TenantSession session, TimeProvider clock, CancellationToken ct)
    {
        if (!await db.Reservations.AnyAsync(row => row.Id == id
                && (row.Status == ReservationStatus.Confirmed || row.Status == ReservationStatus.InProgress), ct))
        {
            throw ApiException.NotFound("reservation");
        }

        if (await db.Files.CountAsync(row => row.ReservationId == id && row.Kind == DocumentFileKind.Photo, ct) >= 40)
        {
            throw ApiException.Conflict("TOO_MANY_PHOTOS", "Forty photos at most.");
        }

        var (bytes, contentType) = await Pictures.ReadPhotoAsync(file, Pictures.MaxPhotoBytes, ct);
        var photo = Fingerprint.File(session.AgencyId, id, DocumentFileKind.Photo, contentType, bytes, clock.GetUtcNow());
        db.Files.Add(photo);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(photo.Id);
    }

    private static async Task<FileContentHttpResult> Download(Guid fileId, FleetlyDb db, CancellationToken ct)
    {
        var file = await db.Files.SingleOrDefaultAsync(row => row.Id == fileId, ct) ?? throw ApiException.NotFound("file");
        return TypedResults.File(file.Bytes, file.ContentType);
    }
}
