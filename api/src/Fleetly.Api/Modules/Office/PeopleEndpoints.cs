using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Fleetly.Api.Modules.Accounts;
using Fleetly.Api.Modules.Messages;
using Fleetly.Api.Modules.Storefront;
using Fleetly.Api.Modules.Tracking;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Contracts;
using Fleetly.Domain.Money;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Office;

public sealed record CustomerRow(Guid Id, string FullName, string Email, string Phone, string City, int Rentals, DateTimeOffset? LastRental);

public sealed record CustomerDetail(CustomerCard Customer, bool Anonymized, IReadOnlyList<OfficeReservation> Reservations);

public sealed record MemberDto(
    Guid UserId, string Name, string Email, string Phone, MemberRole Role, string JobTitle, DateTimeOffset Since, long? PhotoVersion);

public sealed record PendingInvitation(Guid Id, string Email, MemberRole Role, DateTimeOffset ExpiresAt);

public sealed record TeamDto(IReadOnlyList<MemberDto> Members, IReadOnlyList<PendingInvitation> Invitations);

public sealed record InvitationRequest([Required, EmailAddress, StringLength(254)] string Email, MemberRole Role);

public sealed record InvitationLink(string Token, DateTimeOffset ExpiresAt);

public sealed record RoleRequest(MemberRole Role, [Required(AllowEmptyStrings = true), StringLength(60)] string JobTitle);

public sealed record AgencySettings(
    [Required, StringLength(60, MinimumLength = 1)] string Name, [Required, StringLength(120, MinimumLength = 1)] string LegalName,
    [Required, StringLength(200, MinimumLength = 3)] string Address, [Required, StringLength(80, MinimumLength = 1)] string City,
    [Required, StringLength(40, MinimumLength = 3)] string TaxId, [Required, StringLength(40, MinimumLength = 4)] string Phone,
    [Required, EmailAddress, StringLength(254)] string Email, TimeOnly OpensAt, TimeOnly ClosesAt, [Range(0, 1440)] int PreparationMinutes,
    [Range(0, 720)] int LateToleranceMinutes, [Range(1, 168)] int HoldHours, [Range(0, 720)] int FreeCancellationHours, [Range(0, 5000)] int LateCancellationFeeBp,
    [Range(0, 1_000_000)] long FuelFeeMillimes, [Range(30, 200)] int SpeedLimitKmh, [Range(5, 1440)] int IdleAlertMinutes, [Range(1, 30)] int PositionRetentionDays);

public sealed record LegalRuleDto(LegalRuleCode Code, DateOnly EffectiveFrom, long Value, string Unit, string Source);

/// <summary>The account number as printed on the agency's papers: spaces are welcome, the key is checked.</summary>
public sealed record BankRequest(
    [Required, StringLength(80, MinimumLength = 2)] string BankName, [Required, StringLength(120, MinimumLength = 2)] string Holder,
    [Required, StringLength(40, MinimumLength = 20)] string Rib);

public sealed record SettingsDto(AgencySettings Settings, BankDto? Bank, int TermsVersion, string TermsFr, string TermsEn, IReadOnlyList<LegalRuleDto> LegalRules);

public sealed record TermsRequest([Required, StringLength(20_000, MinimumLength = 50)] string Fr, [Required, StringLength(20_000, MinimumLength = 50)] string En);

public sealed record JournalEntry(DateTimeOffset At, string UserName, string Action, string Subject, IReadOnlyDictionary<string, string> Details);

public sealed record JournalPage(IReadOnlyList<JournalEntry> Items, string? Next);

public sealed record AlertDto(
    Guid Id, AlertKind Kind, Guid VehicleId, string VehicleName, string Plate, string Subject, IReadOnlyDictionary<string, string> Details,
    DateTimeOffset OpenedAt, DateTimeOffset? ClosedAt, DateTimeOffset? AcknowledgedAt);

internal static class PeopleEndpoints
{
    private const int PageSize = 50;
    private static readonly TimeSpan InvitationLife = TimeSpan.FromDays(7);

    public static void MapPeople(this IEndpointRouteBuilder office, IEndpointRouteBuilder admin)
    {
        office.MapGet("/customers", ListCustomers);
        office.MapGet("/customers/{id:guid}", GetCustomer);
        office.MapGet("/alerts", ListAlerts);
        office.MapPost("/alerts/{id:guid}/acknowledgement", Acknowledge);
        office.MapGet("/team/{userId:guid}/photo", GetPhoto);
        admin.MapPost("/customers/{id:guid}/anonymization", Anonymize);
        admin.MapGet("/team", GetTeam);
        admin.MapPost("/team/invitations", Invite);
        admin.MapDelete("/team/invitations/{id:guid}", CancelInvitation);
        admin.MapPut("/team/{userId:guid}", ChangeRole);
        admin.MapDelete("/team/{userId:guid}", RemoveMember);
        admin.MapGet("/settings", GetSettings);
        admin.MapPut("/settings", UpdateSettings);
        admin.MapPut("/bank", SetBank);
        admin.MapDelete("/bank", RemoveBank);
        admin.MapPost("/terms", AddTerms);
        admin.MapGet("/journal", GetJournal);
    }

    // ------------------------------------------------------------ customers

    private static async Task<Ok<List<CustomerRow>>> ListCustomers([StringLength(80)] string? search, FleetlyDb db, CancellationToken ct)
    {
        var text = search?.Trim() ?? "";
        var pattern = $"%{text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
        return TypedResults.Ok(await db.Customers
            .Where(row => row.AnonymizedAt == null && (text == "" || EF.Functions.ILike(row.FullName, pattern) || EF.Functions.ILike(row.Email, pattern)
                || EF.Functions.ILike(row.Phone, pattern)))
            .OrderBy(row => row.FullName).ThenBy(row => row.Id).Take(100)
            .Select(row => new CustomerRow(row.Id, row.FullName, row.Email, row.Phone, row.City,
                db.Reservations.Count(reservation => reservation.CustomerId == row.Id && reservation.Status == ReservationStatus.Completed),
                db.Reservations.Where(reservation => reservation.CustomerId == row.Id && reservation.Status != ReservationStatus.Expired
                    && reservation.Status != ReservationStatus.Cancelled).Max(reservation => (DateTimeOffset?)reservation.StartsAt))).ToListAsync(ct));
    }

    private static async Task<Ok<CustomerDetail>> GetCustomer(Guid id, FleetlyDb db, CancellationToken ct)
    {
        var customer = await db.Customers.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw ApiException.NotFound("customer");
        return TypedResults.Ok(new CustomerDetail(new CustomerCard(customer.Id, customer.FullName, customer.Email, customer.Phone, customer.Address, customer.City,
            customer.BirthDate, customer.LicenseNumber, customer.LicenseIssuedOn, customer.Document(),
            customer.WhatsappAgreedAt != null), customer.AnonymizedAt != null,
            await db.OfficeView(row => row.CustomerId == id).Take(200).ToListAsync(ct)));
    }

    private static async Task<NoContent> Anonymize(Guid id, FleetlyDb db, AuditLog audit, TimeProvider clock, CancellationToken ct)
    {
        var customer = await db.Customers.AsTracking().SingleOrDefaultAsync(row => row.Id == id && row.AnonymizedAt == null, ct) ?? throw ApiException.NotFound("customer");
        if (await db.Reservations.AnyAsync(row => row.CustomerId == id && (row.Status == ReservationStatus.PendingPayment
                || row.Status == ReservationStatus.Confirmed || row.Status == ReservationStatus.InProgress), ct))
        {
            throw ApiException.Conflict("LIVE_RESERVATIONS", "This customer still has a reservation.");
        }

        customer.Anonymize(clock.GetUtcNow());
        audit.Write("customer.anonymized", id.ToString()); // no name here: the journal must forget it too
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    // ------------------------------------------------------------ team

    private static async Task<Ok<TeamDto>> GetTeam(FleetlyDb db, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var pictures = await db.UserPhotos.Select(row => new { row.UserId, row.UpdatedAt }).ToDictionaryAsync(row => row.UserId, row => row.UpdatedAt, ct);
        var members = await (from member in db.Members
                             join user in db.Users on member.UserId equals user.Id
                             orderby member.Role, member.DisplayName
                             select new { Member = member, user.Phone }).ToListAsync(ct);
        return TypedResults.Ok(new TeamDto(
            members.ConvertAll(row => new MemberDto(row.Member.UserId, row.Member.DisplayName, row.Member.Email, row.Phone, row.Member.Role, row.Member.JobTitle,
                row.Member.CreatedAt, pictures.TryGetValue(row.Member.UserId, out var at) ? at.ToUnixTimeMilliseconds() : null)),
            await db.Invitations.Where(row => row.AcceptedAt == null && row.ExpiresAt > now).OrderBy(row => row.ExpiresAt)
                .Select(row => new PendingInvitation(row.Id, row.Email, row.Role, row.ExpiresAt)).ToListAsync(ct)));
    }

    /// <summary>A colleague's picture. PostgreSQL only gives those of the members of this agency.</summary>
    private static async Task<FileContentHttpResult> GetPhoto(Guid userId, HttpContext http, FleetlyDb db, CancellationToken ct) =>
        http.SendPhoto(await db.UserPhotos.SingleOrDefaultAsync(row => row.UserId == userId, ct));

    /// <summary>Sent by e-mail, and shown once to be given by hand: only the fingerprint of its secret is kept.</summary>
    private static async Task<Ok<InvitationLink>> Invite(
        InvitationRequest request, HttpContext http, FleetlyDb db, TenantSession session, Outbox outbox, AuditLog audit, TimeProvider clock, CancellationToken ct)
    {
        var email = request.Email.Trim();
        if ((await db.Members.Select(row => row.Email).ToListAsync(ct)).Contains(email, StringComparer.OrdinalIgnoreCase))
        {
            throw ApiException.Conflict("ALREADY_MEMBER", "This person is already in the team.");
        }

        var secret = RandomNumberGenerator.GetHexString(48, lowercase: true);
        var now = clock.GetUtcNow();
        var invitation = new AgencyInvitation
        {
            AgencyId = session.AgencyId,
            Email = email,
            Role = request.Role,
            TokenHash = AccountEndpoints.Hash(secret),
            ExpiresAt = now + InvitationLife,
            CreatedBy = session.UserId,
            CreatedAt = now,
        };
        db.Invitations.Add(invitation);
        var token = $"{session.AgencyId:N}.{secret}";
        outbox.ToInvited(invitation, token, http.User.DisplayName(), await db.Users.Where(row => row.Id == session.UserId).Select(row => row.Locale).SingleAsync(ct));
        audit.Write("team.invited", email, ("role", request.Role.ToString()));
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new InvitationLink(token, invitation.ExpiresAt));
    }

    private static async Task<NoContent> CancelInvitation(Guid id, FleetlyDb db, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (await db.Invitations.Where(row => row.Id == id && row.AcceptedAt == null).ExecuteUpdateAsync(set => set.SetProperty(row => row.ExpiresAt, now), ct) == 0)
        {
            throw ApiException.NotFound("invitation");
        }

        return TypedResults.NoContent();
    }

    private static async Task<NoContent> ChangeRole(Guid userId, RoleRequest request, FleetlyDb db, TenantSession session, AuditLog audit, CancellationToken ct)
    {
        var member = await LockTeamAsync(userId, request.Role == MemberRole.Admin, db, session, ct);
        if (member.Role != request.Role)
        {
            audit.Write("team.role", member.DisplayName, ("from", member.Role.ToString()), ("to", request.Role.ToString()));
        }

        (member.Role, member.JobTitle) = (request.Role, request.JobTitle.Trim());
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> RemoveMember(Guid userId, FleetlyDb db, TenantSession session, LiveUpdates live, AuditLog audit, CancellationToken ct)
    {
        var member = await LockTeamAsync(userId, false, db, session, ct);
        db.Members.Remove(member);
        audit.Write("team.removed", member.DisplayName);
        await db.SaveChangesAsync(ct);
        var agencyId = session.AgencyId;
        session.AfterCommit(_ =>
        {
            live.Disconnect(agencyId, userId);
            return Task.CompletedTask;
        });
        return TypedResults.NoContent();
    }

    /// <summary>The whole team is locked: two administrators cannot remove each other at the same time.</summary>
    private static async Task<AgencyMember> LockTeamAsync(Guid userId, bool staysAdmin, FleetlyDb db, TenantSession session, CancellationToken ct)
    {
        var agencyId = session.AgencyId;
        var team = await db.Members.FromSql($"SELECT * FROM fleetly.agency_member WHERE agency_id = {agencyId} ORDER BY user_id FOR UPDATE").AsTracking().ToListAsync(ct);
        var member = team.Find(row => row.UserId == userId) ?? throw ApiException.NotFound("member");
        if (!staysAdmin && !team.Exists(row => row.Role == MemberRole.Admin && row.UserId != userId))
        {
            throw ApiException.Conflict("LAST_ADMIN", "The agency needs at least one administrator.");
        }

        return member;
    }

    // ------------------------------------------------------------ settings and journal

    private static async Task<Ok<SettingsDto>> GetSettings(FleetlyDb db, TenantSession session, CancellationToken ct)
    {
        var agency = await db.Agencies.SingleAsync(row => row.Id == session.AgencyId, ct);
        var terms = await db.Terms.OrderByDescending(row => row.Version).FirstAsync(ct);
        return TypedResults.Ok(new SettingsDto(
            new AgencySettings(agency.Name, agency.LegalName, agency.Address, agency.City, agency.TaxId, agency.Phone, agency.Email, agency.OpensAt, agency.ClosesAt,
                agency.PreparationMinutes, agency.LateToleranceMinutes, agency.HoldHours, agency.FreeCancellationHours, agency.LateCancellationFeeBp,
                agency.FuelFeeMillimes, agency.SpeedLimitKmh, agency.IdleAlertMinutes, agency.PositionRetentionDays),
            await db.BankAsync(ct), terms.Version, terms.BodyFr, terms.BodyEn,
            await db.LegalRules.OrderBy(row => row.Code).ThenBy(row => row.EffectiveFrom)
                .Select(row => new LegalRuleDto(row.Code, row.EffectiveFrom, row.Value, row.Unit, row.Source)).ToListAsync(ct)));
    }

    private static async Task<NoContent> UpdateSettings(
        AgencySettings request, FleetlyDb db, TenantSession session, AgencyDirectory directory, AuditLog audit, CancellationToken ct)
    {
        if (request.ClosesAt <= request.OpensAt)
        {
            throw ApiException.Invalid("INVALID_PERIOD", "The agency closes before it opens.");
        }

        var agency = await db.Agencies.AsTracking().SingleAsync(row => row.Id == session.AgencyId, ct);
        (agency.Name, agency.LegalName, agency.Address, agency.City) = (request.Name.Trim(), request.LegalName.Trim(), request.Address.Trim(), request.City.Trim());
        (agency.TaxId, agency.Phone, agency.Email) = (request.TaxId.Trim(), request.Phone.Trim(), request.Email.Trim());
        (agency.OpensAt, agency.ClosesAt, agency.PreparationMinutes) = (request.OpensAt, request.ClosesAt, request.PreparationMinutes);
        (agency.LateToleranceMinutes, agency.HoldHours) = (request.LateToleranceMinutes, request.HoldHours);
        (agency.FreeCancellationHours, agency.LateCancellationFeeBp) = (request.FreeCancellationHours, request.LateCancellationFeeBp);
        (agency.FuelFeeMillimes, agency.SpeedLimitKmh) = (request.FuelFeeMillimes, request.SpeedLimitKmh);
        (agency.IdleAlertMinutes, agency.PositionRetentionDays) = (request.IdleAlertMinutes, request.PositionRetentionDays);
        audit.Write("settings.changed", agency.Name);
        await db.SaveChangesAsync(ct);
        ForgetAfterCommit(session, directory, agency);
        return TypedResults.NoContent();
    }

    private static void ForgetAfterCommit(TenantSession session, AgencyDirectory directory, Agency agency) => session.AfterCommit(_ =>
    {
        directory.Forget(agency.Slug);
        return Task.CompletedTask;
    });

    /// <summary>The money of the customers goes to this account: every change is written in the journal, with its last digits.</summary>
    private static async Task<Ok<BankDto>> SetBank(
        BankRequest request, FleetlyDb db, TenantSession session, AgencyDirectory directory, AuditLog audit, TimeProvider clock, CancellationToken ct)
    {
        var rib = Rib.Read(request.Rib)
            ?? throw ApiException.Invalid("INVALID_RIB", "A Tunisian account number has 20 digits, and its last two are a key.");
        var agency = await db.Agencies.AsTracking().SingleAsync(row => row.Id == session.AgencyId, ct);
        var bank = await db.Banks.AsTracking().SingleOrDefaultAsync(ct);
        if (bank is null)
        {
            bank = new AgencyBank { AgencyId = agency.Id, BankName = "", Holder = "", Rib = "" };
            db.Banks.Add(bank);
        }

        audit.Write("settings.bank", request.BankName.Trim(), ("account", $"… {rib[^4..]}"));
        (bank.BankName, bank.Holder, bank.Rib, bank.UpdatedAt) = (request.BankName.Trim(), request.Holder.Trim(), rib, clock.GetUtcNow());
        agency.AcceptsTransfer = true;
        await db.SaveChangesAsync(ct);
        ForgetAfterCommit(session, directory, agency);
        return TypedResults.Ok(new BankDto(bank.BankName, bank.Holder, bank.Rib, Rib.Iban(rib)));
    }

    private static async Task<NoContent> RemoveBank(
        FleetlyDb db, TenantSession session, AgencyDirectory directory, AuditLog audit, CancellationToken ct)
    {
        var bank = await db.Banks.AsTracking().SingleOrDefaultAsync(ct) ?? throw ApiException.NotFound("bank account");
        var agency = await db.Agencies.AsTracking().SingleAsync(row => row.Id == session.AgencyId, ct);
        audit.Write("settings.bank_removed", bank.BankName);
        db.Banks.Remove(bank);
        agency.AcceptsTransfer = false;
        await db.SaveChangesAsync(ct);
        ForgetAfterCommit(session, directory, agency);
        return TypedResults.NoContent();
    }

    /// <summary>A new version for the next contracts. The ones already signed keep their own copy.</summary>
    private static async Task<Ok<int>> AddTerms(TermsRequest request, FleetlyDb db, TenantSession session, AuditLog audit, TimeProvider clock, CancellationToken ct)
    {
        var version = await db.Terms.MaxAsync(row => row.Version, ct) + 1;
        db.Terms.Add(new TermsVersion { AgencyId = session.AgencyId, Version = version, BodyFr = request.Fr.Trim(), BodyEn = request.En.Trim(), CreatedAt = clock.GetUtcNow() });
        audit.Write("terms.changed", $"v{version}");
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(version);
    }

    private static async Task<Ok<JournalPage>> GetJournal(string? after, FleetlyDb db, CancellationToken ct)
    {
        var (beforeDate, beforeId) = Cursor.Read(after);
        var rows = await db.Audit.Where(row => beforeDate == null || row.At < beforeDate || (row.At == beforeDate && row.Id.CompareTo(beforeId) < 0))
            .OrderByDescending(row => row.At).ThenByDescending(row => row.Id).Take(PageSize + 1).ToListAsync(ct);
        var page = rows.Count > PageSize ? rows[..PageSize] : rows;
        return TypedResults.Ok(new JournalPage(page.ConvertAll(row => new JournalEntry(row.At, row.UserName, row.Action, row.Subject, row.Details)),
            rows.Count > PageSize ? Cursor.Write(page[^1].At, page[^1].Id) : null));
    }

    // ------------------------------------------------------------ alerts

    private static async Task<Ok<List<AlertDto>>> ListAlerts(bool? all, FleetlyDb db, CancellationToken ct) =>
        TypedResults.Ok(await (from alert in db.Alerts
                               where all == true || (alert.ClosedAt == null && alert.AcknowledgedAt == null)
                               join vehicle in db.Vehicles on alert.VehicleId equals vehicle.Id
                               orderby alert.OpenedAt descending
                               select new AlertDto(alert.Id, alert.Kind, vehicle.Id, vehicle.Name, vehicle.Plate, alert.Subject, alert.Details,
                                   alert.OpenedAt, alert.ClosedAt, alert.AcknowledgedAt)).Take(200).ToListAsync(ct));

    private static async Task<NoContent> Acknowledge(Guid id, FleetlyDb db, TenantSession session, LiveUpdates live, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var userId = session.UserId;
        if (await db.Alerts.Where(row => row.Id == id && row.AcknowledgedAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.AcknowledgedAt, now).SetProperty(row => row.AcknowledgedBy, userId), ct) == 0)
        {
            throw ApiException.NotFound("alert");
        }

        live.AlertsChangedAfterCommit(session);
        return TypedResults.NoContent();
    }
}
