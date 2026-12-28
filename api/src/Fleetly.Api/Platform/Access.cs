using System.Security.Claims;
using Fleetly.Domain;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;

namespace Fleetly.Api.Platform;

/// <summary>The agency of the current request, set by the filters below.</summary>
internal sealed class CurrentAgency
{
    private Agency? _agency;

    public Agency Value
    {
        get => _agency ?? throw new InvalidOperationException("This endpoint has no agency.");
        set => _agency = value;
    }
}

internal static class AccessExtensions
{
    public static Guid UserId(this ClaimsPrincipal user) =>
        Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("Not signed in."));

    public static Guid? UserIdOrNull(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public static string DisplayName(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.GivenName) ?? "";

    /// <summary>Anyone: sees vehicles, prices and occupied periods.</summary>
    public static RouteGroupBuilder ForVisitors(this RouteGroupBuilder group) =>
        group.WithMetadata(new Audience("visitor")).InTransaction(async (session, agency, _, ct) =>
        {
            await session.OpenPublicAsync(agency.Id, ct);
            return true;
        });

    /// <summary>A signed-in customer: sees their own reservations, contracts and invoices.</summary>
    public static RouteGroupBuilder ForCustomers(this RouteGroupBuilder group)
    {
        group.RequireAuthorization();
        return group.WithMetadata(new Audience("customer")).InTransaction(async (session, agency, user, ct) =>
        {
            await session.OpenCustomerAsync(agency.Id, user.UserId(), ct);
            return true;
        });
    }

    /// <summary>Whoever holds a secret link. The endpoint checks the secret itself, and answers 404 without it.</summary>
    public static RouteGroupBuilder ForLinks(this RouteGroupBuilder group) =>
        group.WithMetadata(new Audience("link")).InTransaction(async (session, agency, _, ct) =>
        {
            await session.OpenSystemAsync(agency.Id, ct);
            return true;
        });

    /// <summary>A member of the agency. Everyone else gets a 404: the back office does not say that it exists.</summary>
    public static RouteGroupBuilder ForStaff(this RouteGroupBuilder group, bool adminOnly = false)
    {
        group.RequireAuthorization();
        return group.WithMetadata(new Audience(adminOnly ? "admin" : "staff")).InTransaction(async (session, agency, user, ct) =>
        {
            if (!await session.OpenStaffAsync(agency.Id, user.UserId(), ct))
            {
                return false;
            }

            return !adminOnly || session.MemberRole == MemberRole.Admin
                ? true
                : throw new ApiException(StatusCodes.Status403Forbidden, "ADMIN_ONLY", "Only an administrator can do this.");
        });
    }

    /// <summary>One request, one transaction: saved when the answer is a success, undone otherwise.</summary>
    private static RouteGroupBuilder InTransaction(
        this RouteGroupBuilder group, Func<TenantSession, Agency, ClaimsPrincipal, CancellationToken, Task<bool>> open)
    {
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var services = http.RequestServices;
            var cancellationToken = http.RequestAborted;
            var agency = await services.GetRequiredService<AgencyDirectory>()
                .GetAsync((string)http.GetRouteValue("agency")!, cancellationToken);
            var session = services.GetRequiredService<TenantSession>();
            if (!await open(session, agency, http.User, cancellationToken))
            {
                throw ApiException.NotFound("agency");
            }

            services.GetRequiredService<CurrentAgency>().Value = agency;
            var result = await next(context);
            if (result is IStatusCodeHttpResult { StatusCode: >= 400 })
            {
                await session.RollbackAsync();
            }
            else if (session.IsOpen)
            {
                await session.CommitAsync(cancellationToken);
            }

            return result;
        });
        return group;
    }

    /// <summary>
    /// A form on another site cannot act in the name of a signed-in visitor: every change needs a token that only
    /// our own pages can read. The GPS boxes have their own key instead.
    /// </summary>
    public static RouteGroupBuilder RequireAntiforgeryToken(this RouteGroupBuilder group)
    {
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var changes = !(HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method));
            if (changes && !await http.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(http))
            {
                throw new ApiException(StatusCodes.Status400BadRequest, "ANTIFORGERY", "Reload the page and try again.");
            }

            return await next(context);
        });
        return group;
    }
}

/// <summary>Who an endpoint is for. A test reads it on every route: an endpoint without it fails the build.</summary>
internal sealed record Audience(string Name);
