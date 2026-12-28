using System.ComponentModel.DataAnnotations;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Contracts;
using Fleetly.Domain.Fleet;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fleetly.Api.Modules.Office;

/// <summary>What a person tells about their agency to open it. Slug: its address on the site, for good.</summary>
public sealed record NewAgencyRequest(
    [Required, StringLength(60, MinimumLength = 2)] string Name,
    [Required, RegularExpression("[a-z0-9][a-z0-9-]{1,38}[a-z0-9]")] string Slug,
    [Required, StringLength(120, MinimumLength = 2)] string LegalName, [Required, StringLength(200, MinimumLength = 3)] string Address,
    [Required, StringLength(80, MinimumLength = 1)] string City, [Required, StringLength(40, MinimumLength = 3)] string TaxId,
    [Required, StringLength(40, MinimumLength = 4)] string Phone, [Required, EmailAddress, StringLength(254)] string Email);

/// <summary>
/// Opens an agency from the site: its default terms, its price categories, and the person as administrator, all or
/// nothing. Its storefront stays out of the home page until it has a car.
/// </summary>
internal sealed class AgencyOpening(FleetlyDb db, TenantSession session, AgencyDirectory directory, AuditLog audit, TimeProvider clock)
{
    private const int MaxPerAccount = 3;

    public async Task OpenAsync(AppUser founder, NewAgencyRequest request, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var agency = new Agency
        {
            Slug = request.Slug,
            Name = request.Name.Trim(),
            LegalName = request.LegalName.Trim(),
            Address = request.Address.Trim(),
            City = request.City.Trim(),
            TaxId = request.TaxId.Trim(),
            Phone = request.Phone.Trim(),
            Email = request.Email.Trim(),
            CreatedAt = now,
        };
        await session.OpenNewAgencyAsync(agency.Id, founder.Id, ct);
        // Two clicks at the same moment wait for each other here, so that the count below is right.
        var key = $"open-agency:{founder.Id:N}";
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        if (await db.Members.IgnoreQueryFilters().CountAsync(row => row.UserId == founder.Id && row.Role == MemberRole.Admin, ct) >= MaxPerAccount)
        {
            throw new ApiException(StatusCodes.Status409Conflict, "TOO_MANY_AGENCIES", "This account already manages three agencies.");
        }

        db.Agencies.Add(agency);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { ConstraintName: "agency_slug_key" })
        {
            throw new ApiException(StatusCodes.Status409Conflict, "SLUG_TAKEN", "Another agency already uses this address.");
        }

        db.Terms.Add(new TermsVersion { AgencyId = agency.Id, Version = 1, BodyFr = DefaultTerms.French, BodyEn = DefaultTerms.English, CreatedAt = now });
        db.Classes.AddRange(StarterClasses.For(agency.Id));
        db.Members.Add(new AgencyMember
        {
            AgencyId = agency.Id,
            UserId = founder.Id,
            Role = MemberRole.Admin,
            DisplayName = founder.FullName,
            Email = founder.Email,
            CreatedAt = now,
        });
        audit.Write("agency.opened", agency.Name);
        await db.SaveChangesAsync(ct);
        session.AfterCommit(_ =>
        {
            directory.Forget(agency.Slug); // somebody may have looked for this address a moment ago
            return Task.CompletedTask;
        });
        await session.CommitAsync(ct);
    }
}
