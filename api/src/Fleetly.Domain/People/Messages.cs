namespace Fleetly.Domain.People;

/// <summary>A code or a link sent to an address, to prove that it belongs to the account.</summary>
public sealed class AccountToken
{
    public Guid UserId { get; init; }
    public AccountTokenPurpose Purpose { get; init; }
    public required string TokenHash { get; init; }
    public int Failures { get; init; }
    public int SentCount { get; init; }
    public DateTimeOffset FirstSentAt { get; init; }
    public DateTimeOffset SentAt { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
}

/// <summary>One line of the outbox. What it says is written when it leaves, from the state of that moment.</summary>
public sealed class OutgoingMessage
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid? AgencyId { get; init; }
    public MessageChannel Channel { get; init; }
    public OutgoingKind Kind { get; init; }
    public Guid? MessageId { get; init; }
    public string Recipient { get; init; } = "";
    public IReadOnlyDictionary<string, string> Data { get; init; } = new Dictionary<string, string>();
    public MessageStatus Status { get; init; }
    public int Attempts { get; init; }
    public DateTimeOffset NextAttemptAt { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? SentAt { get; init; }
    public string ProviderId { get; init; } = "";
    public string LastError { get; init; } = "";
}
