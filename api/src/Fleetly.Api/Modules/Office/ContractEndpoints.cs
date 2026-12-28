using System.ComponentModel.DataAnnotations;
using Fleetly.Api.Platform;
using Fleetly.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Office;

internal static class ContractEndpoints
{
    private const string Pdf = "application/pdf";

    public static void MapContract(this IEndpointRouteBuilder rental)
    {
        rental.MapPut("/contract", Fill);
        rental.MapGet("/contract/file", Print);
        rental.MapPost("/contract/link", Send);
    }

    /// <summary>For whoever holds the link: the secret in the address is the key, and it stops working after the rental.</summary>
    public static void MapSharedContracts(this IEndpointRouteBuilder api)
    {
        var shared = api.MapGroup("/agencies/{agency}/contracts/{secret}").WithTags("Contracts").ForLinks();
        shared.MapGet("", Open);
        shared.MapGet("/file", OpenFile);
    }

    private static async Task<Ok<OfficeReservationDetail>> Fill(
        Guid id, ContractFillRequest request, ContractService contracts, FleetlyDb db, TimeProvider clock, CancellationToken ct)
    {
        await contracts.FillAsync(id, request, ct);
        return TypedResults.Ok(await CalendarEndpoints.DetailAsync(id, db, clock, ct));
    }

    private static async Task<FileContentHttpResult> Print(Guid id, CurrentAgency current, ContractService contracts, CancellationToken ct) =>
        TypedResults.File(await contracts.PdfAsync(current.Value, id, ct), Pdf);

    private static async Task<Ok<ContractLinkCreated>> Send(Guid id, CurrentAgency current, ContractService contracts, CancellationToken ct) =>
        TypedResults.Ok(await contracts.SendAsync(current.Value, id, ct));

    private static async Task<Ok<SharedContract>> Open(
        [StringLength(64, MinimumLength = 32)] string secret, CurrentAgency current, ContractService contracts, CancellationToken ct) =>
        TypedResults.Ok(await contracts.OpenLinkAsync(current.Value, secret, ct));

    private static async Task<FileContentHttpResult> OpenFile(
        [StringLength(64, MinimumLength = 32)] string secret, CurrentAgency current, ContractService contracts, CancellationToken ct) =>
        TypedResults.File(await contracts.LinkPdfAsync(current.Value, secret, ct), Pdf);

    /// <summary>A signed-in customer reads their own contract, signed or still a draft.</summary>
    public static async Task<FileContentHttpResult> PrintMine(
        Guid id, CurrentAgency current, TenantSession session, FleetlyDb db, ContractService contracts, CancellationToken ct)
    {
        // PostgreSQL only shows the reservations of this customer; the rest is read with the rights of the agency.
        if (!await db.Reservations.AnyAsync(row => row.Id == id && row.CustomerId == session.CustomerId, ct))
        {
            throw ApiException.NotFound("reservation");
        }

        await session.ActForAgencyAsync(ct);
        return TypedResults.File(await contracts.PdfAsync(current.Value, id, ct), Pdf);
    }
}
