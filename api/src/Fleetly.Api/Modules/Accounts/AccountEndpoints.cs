using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Fleetly.Api.Modules.Messages;
using Fleetly.Api.Modules.Office;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Accounts;

public sealed record SignInRequest([Required, StringLength(254)] string Email, [Required, StringLength(128)] string Password);

public sealed record RegisterRequest(
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128, MinimumLength = 10)] string Password,
    [Required, StringLength(120, MinimumLength = 1)] string FullName,
    [Required, RegularExpression("fr|en")] string Locale);

public sealed record ProfileRequest(
    [Required, StringLength(120, MinimumLength = 1)] string FullName, [Required(AllowEmptyStrings = true), StringLength(40)] string Phone,
    [Required(AllowEmptyStrings = true), StringLength(200)] string Address, [Required(AllowEmptyStrings = true), StringLength(80)] string City,
    DateOnly? BirthDate, [Required, RegularExpression("fr|en")] string Locale);

public sealed record PasswordRequest(
    [Required, StringLength(128)] string Current, [Required, StringLength(128, MinimumLength = 10)] string Next);

public sealed record CodeRequest([Required, RegularExpression("[0-9]{6}")] string Code);

public sealed record ForgottenRequest([Required, EmailAddress, StringLength(254)] string Email);

public sealed record NewPasswordRequest([Required, StringLength(128, MinimumLength = 10)] string Password);

public sealed record DeleteAccountRequest([Required, StringLength(128)] string Password);

/// <summary>PhotoVersion changes with the picture, so a browser can keep it until then. Nothing: no picture.</summary>
public sealed record SessionAccount(
    Guid Id, string Email, string FullName, string Locale, string Phone, string Address, string City, DateOnly? BirthDate,
    DateTimeOffset MemberSince, bool EmailConfirmed, long? PhotoVersion);

public sealed record SessionAgency(string Slug, string Name, string City, MemberRole Role, string JobTitle, DateTimeOffset Since);

public sealed record SessionDto(SessionAccount? Account, IReadOnlyList<SessionAgency> Agencies);

public sealed record InvitationDto(string AgencyName, string AgencySlug, string Email, MemberRole Role);

internal static class AccountEndpoints
{
    private const int MinimumAge = 16;

    /// <summary>Asking for a new password takes this long whether the account exists or not.</summary>
    private static readonly TimeSpan SameTime = TimeSpan.FromMilliseconds(400);

    /// <summary>Compared when the address is unknown, so that both answers take the same time.</summary>
    private static readonly string DecoyHash = new PasswordHasher<AppUser>().HashPassword(null!, "decoy-password");

    public static void MapAccounts(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("").WithTags("Accounts").WithMetadata(new Audience("account")).RequireAntiforgeryToken();
        group.MapGet("/session", GetSession);
        group.MapPost("/session", SignIn).RequireRateLimiting(RateLimits.SignIn);
        group.MapDelete("/session", SignOut);
        group.MapPost("/accounts", Register).RequireRateLimiting(RateLimits.SignIn);
        group.MapPost("/accounts/me/confirmation", Confirm).RequireAuthorization().RequireRateLimiting(RateLimits.SignIn);
        group.MapPost("/accounts/me/confirmation/code", SendCode).RequireAuthorization().RequireRateLimiting(RateLimits.SignIn);
        group.MapPost("/password-resets", ForgetPassword).RequireRateLimiting(RateLimits.SignIn);
        group.MapPost("/password-resets/{token}", ResetPassword).RequireRateLimiting(RateLimits.SignIn);
        group.MapPut("/accounts/me", UpdateProfile).RequireAuthorization();
        group.MapGet("/accounts/me/photo", GetPhoto).RequireAuthorization();
        // The antiforgery token is checked by the filter of the group, like everywhere else.
        group.MapPut("/accounts/me/photo", ChangePhoto).RequireAuthorization().DisableAntiforgery();
        group.MapDelete("/accounts/me/photo", RemovePhoto).RequireAuthorization();
        group.MapPost("/accounts/me/password", ChangePassword).RequireAuthorization().RequireRateLimiting(RateLimits.SignIn);
        group.MapPost("/accounts/me/deletion", DeleteAccount).RequireAuthorization().RequireRateLimiting(RateLimits.SignIn);
        group.MapGet("/invitations/{token}", GetInvitation).RequireRateLimiting(RateLimits.SignIn);
        group.MapPost("/agencies", OpenAgency).RequireAuthorization().RequireRateLimiting(RateLimits.SignIn);
        group.MapPost("/invitations/{token}", AcceptInvitation).RequireAuthorization().RequireRateLimiting(RateLimits.SignIn);
    }

    private static async Task<Ok<SessionDto>> GetSession(
        HttpContext http, UserManager<AppUser> users, TenantSession session, FleetlyDb db, IAntiforgery antiforgery, CancellationToken ct)
    {
        var user = http.User.UserIdOrNull() is { } id ? await users.FindByIdAsync(id.ToString()) : null;
        return TypedResults.Ok(await DescribeAsync(http, user, session, db, antiforgery, ct));
    }

    private static async Task<Ok<SessionDto>> SignIn(
        SignInRequest request, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn,
        IPasswordHasher<AppUser> hasher, TenantSession session, FleetlyDb db, IAntiforgery antiforgery, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            hasher.VerifyHashedPassword(null!, DecoyHash, request.Password);
            throw WrongCredentials();
        }

        var result = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            throw new ApiException(StatusCodes.Status429TooManyRequests, "ACCOUNT_LOCKED", "Too many failures. Wait a few minutes.");
        }

        if (!result.Succeeded)
        {
            throw WrongCredentials();
        }

        await OpenSessionAsync(http, user, signIn);
        return TypedResults.Ok(await DescribeAsync(http, user, session, db, antiforgery, ct));
    }

    private static async Task<Ok<SessionDto>> SignOut(
        HttpContext http, SignInManager<AppUser> signIn, TenantSession session, FleetlyDb db, IAntiforgery antiforgery, CancellationToken ct)
    {
        await signIn.SignOutAsync();
        http.User = new();
        return TypedResults.Ok(await DescribeAsync(http, null, session, db, antiforgery, ct));
    }

    private static async Task<Ok<SessionDto>> Register(
        RegisterRequest request, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn,
        AccountTokens tokens, TenantSession session, FleetlyDb db, IAntiforgery antiforgery, TimeProvider clock, CancellationToken ct)
    {
        var email = request.Email.Trim();
        var user = new AppUser
        {
            Email = email,
            NormalizedEmail = users.NormalizeEmail(email)!,
            FullName = request.FullName.Trim(),
            Locale = request.Locale,
            CreatedAt = clock.GetUtcNow(),
        };
        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            var code = result.Errors.First().Code;
            throw code is "DuplicateEmail" or "DuplicateUserName"
                ? ApiException.Conflict("EMAIL_TAKEN", "An account already uses this address.")
                : ApiException.Invalid("WEAK_PASSWORD", "Choose a longer password.");
        }

        await tokens.SendCodeAsync(user, ct);
        await OpenSessionAsync(http, user, signIn);
        return TypedResults.Ok(await DescribeAsync(http, user, session, db, antiforgery, ct));
    }

    private static async Task<Ok<SessionDto>> Confirm(
        CodeRequest request, HttpContext http, UserManager<AppUser> users, AccountTokens tokens, TenantSession session, FleetlyDb db,
        IAntiforgery antiforgery, TimeProvider clock, CancellationToken ct)
    {
        var user = await RequireUserAsync(http, users);
        if (user.EmailConfirmedAt is null)
        {
            if (!await tokens.UseAsync(user.Id, AccountTokenPurpose.ConfirmEmail, request.Code, ct))
            {
                throw ApiException.Invalid("WRONG_CODE", "This code is wrong or too old. Ask for a new one.");
            }

            user.EmailConfirmedAt = clock.GetUtcNow();
            await users.UpdateAsync(user);
        }

        return TypedResults.Ok(await DescribeAsync(http, user, session, db, antiforgery, ct));
    }

    private static async Task<NoContent> SendCode(HttpContext http, UserManager<AppUser> users, AccountTokens tokens, CancellationToken ct)
    {
        var user = await RequireUserAsync(http, users);
        return user.EmailConfirmedAt is not null || await tokens.SendCodeAsync(user, ct)
            ? TypedResults.NoContent()
            : throw new ApiException(StatusCodes.Status429TooManyRequests, "CODE_JUST_SENT", "A code was sent a moment ago. Wait a minute.");
    }

    /// <summary>The answer never says whether an account uses this address, not even by the time it takes.</summary>
    private static async Task<NoContent> ForgetPassword(ForgottenRequest request, UserManager<AppUser> users, AccountTokens tokens, CancellationToken ct)
    {
        var same = Task.Delay(SameTime, ct);
        if (await users.FindByEmailAsync(request.Email.Trim()) is { } user)
        {
            await tokens.SendResetLinkAsync(user, ct);
        }

        await same;
        return TypedResults.NoContent();
    }

    /// <summary>Whoever opens the link owns the mailbox: the address is confirmed, and a locked account opens again.</summary>
    private static async Task<NoContent> ResetPassword(
        string token, NewPasswordRequest request, UserManager<AppUser> users, AccountTokens tokens, Outbox outbox, FleetlyDb db,
        TimeProvider clock, CancellationToken ct)
    {
        var parts = token.Split('.');
        if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "N", out var userId)
            || !await tokens.UseAsync(userId, AccountTokenPurpose.ResetPassword, parts[1], ct)
            || await users.FindByIdAsync(userId.ToString()) is not { } user)
        {
            throw ApiException.Invalid("LINK_EXPIRED", "This link was already used or is too old. Ask for a new one.");
        }

        user.PasswordHash = users.PasswordHasher.HashPassword(user, request.Password);
        user.EmailConfirmedAt ??= clock.GetUtcNow();
        (user.LockoutEnd, user.AccessFailedCount) = (null, 0);
        outbox.ToAccount(OutgoingKind.PasswordChanged, user, TimeSpan.FromDays(1));
        await users.UpdateSecurityStampAsync(user); // saves everything, and ends the sessions open elsewhere
        return TypedResults.NoContent();
    }

    private static async Task<Ok<SessionDto>> UpdateProfile(
        ProfileRequest request, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn,
        TenantSession session, FleetlyDb db, IAntiforgery antiforgery, TimeProvider clock, CancellationToken ct)
    {
        var user = await RequireUserAsync(http, users);
        if (request.BirthDate is { } born && (born.Year < 1901 || born.AddYears(MinimumAge) > DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime)))
        {
            throw ApiException.Invalid("INVALID_BIRTH_DATE", "Check the date of birth.", new Dictionary<string, object?> { ["minimumAge"] = MinimumAge });
        }

        var renamed = user.FullName != request.FullName.Trim();
        (user.FullName, user.Locale, user.BirthDate) = (request.FullName.Trim(), request.Locale, request.BirthDate);
        (user.Phone, user.Address, user.City) = (request.Phone.Trim(), request.Address.Trim(), request.City.Trim());
        await users.UpdateAsync(user);
        await OpenSessionAsync(http, user, signIn);
        var description = await DescribeAsync(http, user, session, db, antiforgery, ct);
        if (renamed)
        {
            // The name that colleagues read, and that the next contracts carry.
            foreach (var agency in description.Agencies)
            {
                var id = await db.Agencies.Where(row => row.Slug == agency.Slug).Select(row => row.Id).SingleAsync(ct);
                await session.OpenSystemAsync(id, ct);
                await db.Members.Where(row => row.UserId == user.Id).ExecuteUpdateAsync(set => set.SetProperty(row => row.DisplayName, user.FullName), ct);
                await session.CommitAsync(ct);
            }
        }

        return TypedResults.Ok(description);
    }

    private static async Task<FileContentHttpResult> GetPhoto(HttpContext http, TenantSession session, FleetlyDb db, CancellationToken ct)
    {
        var id = http.User.UserId();
        await session.OpenAccountAsync(id, ct);
        return http.SendPhoto(await db.UserPhotos.SingleOrDefaultAsync(row => row.UserId == id, ct));
    }

    private static async Task<Ok<SessionDto>> ChangePhoto(
        IFormFile file, HttpContext http, UserManager<AppUser> users, TenantSession session, FleetlyDb db, IAntiforgery antiforgery,
        TimeProvider clock, CancellationToken ct)
    {
        var user = await RequireUserAsync(http, users);
        var (bytes, contentType) = await Pictures.ReadPhotoAsync(file, Pictures.MaxPortraitBytes, ct);
        await session.OpenAccountAsync(user.Id, ct);
        var photo = await db.UserPhotos.AsTracking().SingleOrDefaultAsync(row => row.UserId == user.Id, ct);
        if (photo is null)
        {
            db.UserPhotos.Add(new UserPhoto { UserId = user.Id, Bytes = bytes, ContentType = contentType, UpdatedAt = clock.GetUtcNow() });
        }
        else
        {
            (photo.Bytes, photo.ContentType, photo.UpdatedAt) = (bytes, contentType, clock.GetUtcNow());
        }

        await db.SaveChangesAsync(ct);
        await session.CommitAsync(ct);
        return TypedResults.Ok(await DescribeAsync(http, user, session, db, antiforgery, ct));
    }

    private static async Task<Ok<SessionDto>> RemovePhoto(
        HttpContext http, UserManager<AppUser> users, TenantSession session, FleetlyDb db, IAntiforgery antiforgery, CancellationToken ct)
    {
        var user = await RequireUserAsync(http, users);
        await session.OpenAccountAsync(user.Id, ct);
        await db.UserPhotos.Where(row => row.UserId == user.Id).ExecuteDeleteAsync(ct);
        await session.CommitAsync(ct);
        return TypedResults.Ok(await DescribeAsync(http, user, session, db, antiforgery, ct));
    }

    /// <summary>The address of a picture carries its version: the browser may keep it, other people's machines may not.</summary>
    public static FileContentHttpResult SendPhoto(this HttpContext http, UserPhoto? photo)
    {
        if (photo is null)
        {
            throw ApiException.NotFound("photo");
        }

        http.Response.Headers.CacheControl = "private, max-age=604800";
        return TypedResults.File(photo.Bytes, photo.ContentType);
    }

    private static async Task<Ok<SessionDto>> ChangePassword(
        PasswordRequest request, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn, Outbox outbox,
        TenantSession session, FleetlyDb db, IAntiforgery antiforgery, CancellationToken ct)
    {
        var user = await RequireUserAsync(http, users);
        // A new stamp ends the sessions open elsewhere.
        var result = await users.ChangePasswordAsync(user, request.Current, request.Next);
        if (!result.Succeeded)
        {
            throw result.Errors.Any(error => error.Code == "PasswordMismatch")
                ? WrongCredentials()
                : ApiException.Invalid("WEAK_PASSWORD", "Choose a longer password.");
        }

        outbox.ToAccount(OutgoingKind.PasswordChanged, user, TimeSpan.FromDays(1));
        await db.SaveChangesAsync(ct);
        await OpenSessionAsync(http, user, signIn);
        return TypedResults.Ok(await DescribeAsync(http, user, session, db, antiforgery, ct));
    }

    private static async Task<Ok<SessionDto>> DeleteAccount(
        DeleteAccountRequest request, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn,
        TenantSession session, FleetlyDb db, IAntiforgery antiforgery, TimeProvider clock, CancellationToken ct)
    {
        var user = await RequireUserAsync(http, users);
        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            throw WrongCredentials();
        }

        await session.OpenAccountAsync(user.Id, ct);
        var member = await db.Members.IgnoreQueryFilters().AnyAsync(row => row.UserId == user.Id, ct);
        var agencies = await db.Customers.IgnoreQueryFilters().Where(row => row.UserId == user.Id).Select(row => row.AgencyId).ToListAsync(ct);
        await session.CommitAsync(ct);
        if (member)
        {
            throw ApiException.Conflict("STILL_MEMBER", "Ask the administrator of your agency to remove you first.");
        }

        // One agency at a time, like everything else. A live rental stops the deletion before anything is erased.
        foreach (var erase in new[] { false, true })
        {
            foreach (var agency in agencies)
            {
                await session.OpenSystemAsync(agency, ct);
                var customer = await db.Customers.AsTracking().SingleAsync(row => row.UserId == user.Id, ct);
                if (await db.Reservations.AnyAsync(row => row.CustomerId == customer.Id
                        && (row.Status == ReservationStatus.PendingPayment || row.Status == ReservationStatus.Confirmed
                            || row.Status == ReservationStatus.InProgress), ct))
                {
                    throw ApiException.Conflict("LIVE_RESERVATIONS", "Finish or cancel your reservations first.");
                }

                if (erase)
                {
                    customer.Anonymize(clock.GetUtcNow());
                    await db.SaveChangesAsync(ct);
                }

                await session.CommitAsync(ct);
                db.ChangeTracker.Clear();
            }
        }

        await users.DeleteAsync(user);
        await signIn.SignOutAsync();
        http.User = new();
        return TypedResults.Ok(await DescribeAsync(http, null, session, db, antiforgery, ct));
    }

    private static async Task<Ok<InvitationDto>> GetInvitation(
        string token, TenantSession session, FleetlyDb db, TimeProvider clock, CancellationToken ct)
    {
        var (invitation, agency) = await FindInvitationAsync(token, session, db, clock, ct);
        return TypedResults.Ok(new InvitationDto(agency.Name, agency.Slug, invitation.Email, invitation.Role));
    }

    private static async Task<Ok<SessionDto>> OpenAgency(
        NewAgencyRequest request, HttpContext http, UserManager<AppUser> users, AgencyOpening opening, TenantSession session, FleetlyDb db,
        IAntiforgery antiforgery, CancellationToken ct)
    {
        var user = await RequireUserAsync(http, users);
        EnsureConfirmed(user);
        await opening.OpenAsync(user, request, ct);
        return TypedResults.Ok(await DescribeAsync(http, user, session, db, antiforgery, ct));
    }

    private static async Task<Ok<SessionDto>> AcceptInvitation(
        string token, HttpContext http, UserManager<AppUser> users, TenantSession session, FleetlyDb db,
        IAntiforgery antiforgery, TimeProvider clock, CancellationToken ct)
    {
        var user = await RequireUserAsync(http, users);
        EnsureConfirmed(user);
        var (invitation, _) = await FindInvitationAsync(token, session, db, clock, ct);
        if (users.NormalizeEmail(invitation.Email) != user.NormalizedEmail)
        {
            throw new ApiException(StatusCodes.Status403Forbidden, "OTHER_ADDRESS", "This invitation is for another address.");
        }

        invitation.AcceptedAt = clock.GetUtcNow();
        db.Members.Add(new AgencyMember
        {
            AgencyId = invitation.AgencyId,
            UserId = user.Id,
            Role = invitation.Role,
            DisplayName = user.FullName,
            Email = user.Email,
            CreatedAt = clock.GetUtcNow(),
        });
        await db.SaveChangesAsync(ct);
        await session.CommitAsync(ct);
        return TypedResults.Ok(await DescribeAsync(http, user, session, db, antiforgery, ct));
    }

    private static async Task<(AgencyInvitation, Agency)> FindInvitationAsync(
        string token, TenantSession session, FleetlyDb db, TimeProvider clock, CancellationToken ct)
    {
        // "agency.secret": the agency opens the right door, and only the fingerprint of the secret is stored.
        var parts = token.Split('.');
        if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "N", out var agencyId))
        {
            throw ApiException.NotFound("invitation");
        }

        await session.OpenSystemAsync(agencyId, ct);
        var hash = Hash(parts[1]);
        var now = clock.GetUtcNow();
        var invitation = await db.Invitations.AsTracking()
            .SingleOrDefaultAsync(row => row.TokenHash == hash && row.AcceptedAt == null && row.ExpiresAt > now, ct)
            ?? throw ApiException.NotFound("invitation");
        return (invitation, await db.Agencies.SingleAsync(row => row.Id == agencyId, ct));
    }

    public static string Hash(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static async Task OpenSessionAsync(HttpContext http, AppUser user, SignInManager<AppUser> signIn)
    {
        await signIn.SignInAsync(user, isPersistent: true);
        // The next antiforgery token must belong to the person who just signed in.
        http.User = await signIn.CreateUserPrincipalAsync(user);
    }

    private static async Task<SessionDto> DescribeAsync(
        HttpContext http, AppUser? user, TenantSession session, FleetlyDb db, IAntiforgery antiforgery, CancellationToken ct)
    {
        var tokens = antiforgery.GetAndStoreTokens(http);
        http.Response.Cookies.Append("XSRF-TOKEN", tokens.RequestToken!, new CookieOptions
        {
            HttpOnly = false,
            SameSite = SameSiteMode.Lax,
            Secure = http.Request.IsHttps,
            Path = "/",
            IsEssential = true,
        });
        if (user is null)
        {
            return new SessionDto(null, []);
        }

        await session.OpenAccountAsync(user.Id, ct);
        var agencies = await (from member in db.Members.IgnoreQueryFilters()
                              join agency in db.Agencies on member.AgencyId equals agency.Id
                              where member.UserId == user.Id
                              orderby agency.Name
                              select new SessionAgency(agency.Slug, agency.Name, agency.City, member.Role, member.JobTitle, member.CreatedAt)).ToListAsync(ct);
        var picture = await db.UserPhotos.Where(row => row.UserId == user.Id).Select(row => (DateTimeOffset?)row.UpdatedAt).SingleOrDefaultAsync(ct);
        await session.CommitAsync(ct);
        return new SessionDto(new SessionAccount(user.Id, user.Email, user.FullName, user.Locale, user.Phone, user.Address, user.City, user.BirthDate,
            user.CreatedAt, user.EmailConfirmedAt is not null, picture?.ToUnixTimeMilliseconds()), agencies);
    }

    private static async Task<AppUser> RequireUserAsync(HttpContext http, UserManager<AppUser> users) =>
        await users.FindByIdAsync(http.User.UserId().ToString())
        ?? throw new ApiException(StatusCodes.Status401Unauthorized, "SIGN_IN", "Sign in first.");

    /// <summary>What involves other people waits until the address is proven.</summary>
    public static void EnsureConfirmed(AppUser user)
    {
        if (user.EmailConfirmedAt is null)
        {
            throw NotConfirmed();
        }
    }

    public static ApiException NotConfirmed() =>
        new(StatusCodes.Status403Forbidden, "EMAIL_NOT_CONFIRMED", "Type the code sent to your address first.");

    private static ApiException WrongCredentials() =>
        new(StatusCodes.Status401Unauthorized, "WRONG_CREDENTIALS", "Wrong address or password.");
}
