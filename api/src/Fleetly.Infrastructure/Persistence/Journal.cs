namespace Fleetly.Infrastructure.Persistence;

/// <summary>Who did what in the back office. Rows can be added, never changed.</summary>
public sealed class AuditEntry
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public DateTimeOffset At { get; init; }
    public Guid? UserId { get; init; }
    public required string UserName { get; init; }
    public required string Action { get; init; }
    public required string Subject { get; init; }
    public IReadOnlyDictionary<string, string> Details { get; init; } = new Dictionary<string, string>();
}

public sealed class DeviceKey
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Name { get; init; }
    public required string KeyHash { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
}
