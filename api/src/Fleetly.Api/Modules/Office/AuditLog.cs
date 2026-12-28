using Fleetly.Api.Platform;
using Fleetly.Infrastructure.Persistence;

namespace Fleetly.Api.Modules.Office;

/// <summary>Who did what. Written in the same transaction as the action: one never exists without the other.</summary>
internal sealed class AuditLog(FleetlyDb db, TenantSession session, IHttpContextAccessor http, TimeProvider clock)
{
    public void Write(string action, string subject, params (string Key, string Value)[] details) => db.Audit.Add(new AuditEntry
    {
        AgencyId = session.AgencyId,
        At = clock.GetUtcNow(),
        UserId = session.UserId,
        UserName = http.HttpContext?.User.DisplayName() is { Length: > 0 } name ? name : "Fleetly",
        Action = action,
        Subject = subject,
        Details = details.ToDictionary(detail => detail.Key, detail => detail.Value),
    });
}
