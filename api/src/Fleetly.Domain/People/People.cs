namespace Fleetly.Domain.People;

/// <summary>An account. It may rent from several agencies and work for others.</summary>
public sealed class AppUser
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Email { get; set; }
    public required string NormalizedEmail { get; set; }
    public required string FullName { get; set; }
    public string PasswordHash { get; set; } = "";
    public string SecurityStamp { get; set; } = "";
    public string Locale { get; set; } = "fr";
    public string Phone { get; set; } = "";
    public string Address { get; set; } = "";
    public string City { get; set; } = "";
    public DateOnly? BirthDate { get; set; }
    public int AccessFailedCount { get; set; }
    public DateTimeOffset? LockoutEnd { get; set; }
    /// <summary>Empty until the owner of the address typed the code sent there.</summary>
    public DateTimeOffset? EmailConfirmedAt { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
}

/// <summary>The picture of an account: seen by its owner and by the colleagues of the same agency.</summary>
public sealed class UserPhoto
{
    public Guid UserId { get; init; }
    public required string ContentType { get; set; }
    public required byte[] Bytes { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>What proves who somebody is, read at the desk.</summary>
public sealed record IdentityDocument(IdentityDocumentKind Kind, string Number);

public sealed class Agency
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Slug { get; init; }
    public required string Name { get; set; }
    public required string LegalName { get; set; }
    public required string Address { get; set; }
    public required string City { get; set; }
    public required string TaxId { get; set; }
    public required string Phone { get; set; }
    public required string Email { get; set; }
    public string TimeZone { get; set; } = "Africa/Tunis";
    public TimeOnly OpensAt { get; set; } = new(6, 0);
    public TimeOnly ClosesAt { get; set; } = new(22, 0);
    public int PreparationMinutes { get; set; } = 120;
    public int LateToleranceMinutes { get; set; } = 30;
    /// <summary>How long a car waits for the advance before it is offered again.</summary>
    public int HoldHours { get; set; } = 48;
    /// <summary>Whether a bank account is set. The account itself is in <see cref="AgencyBank"/>, which visitors cannot read.</summary>
    public bool AcceptsTransfer { get; set; }
    public int FreeCancellationHours { get; set; } = 48;
    public int LateCancellationFeeBp { get; set; } = 3000;
    public long FuelFeeMillimes { get; set; } = 18_000;
    public int SpeedLimitKmh { get; set; } = 120;
    public int IdleAlertMinutes { get; set; } = 180;
    public int PositionRetentionDays { get; set; } = 14;
    /// <summary>An invented agency: simulated GPS positions, and papers that say they have no value.</summary>
    public bool Demo { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

/// <summary>Where customers send their transfers.</summary>
public sealed class AgencyBank
{
    public Guid AgencyId { get; init; }
    public required string BankName { get; set; }
    public required string Holder { get; set; }
    public required string Rib { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class AgencyMember
{
    public Guid AgencyId { get; init; }
    public Guid UserId { get; init; }
    public MemberRole Role { get; set; }
    public required string DisplayName { get; set; }
    public required string Email { get; init; }
    public string JobTitle { get; set; } = "";
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class AgencyInvitation
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Email { get; init; }
    public MemberRole Role { get; init; }
    public required string TokenHash { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public Guid? CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class Customer
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid? UserId { get; set; }
    public required string FullName { get; set; }
    public required string Email { get; set; }
    public required string Phone { get; set; }
    public required string Address { get; set; }
    public required string City { get; set; }
    public DateOnly? BirthDate { get; set; }
    public string? LicenseNumber { get; set; }
    public DateOnly? LicenseIssuedOn { get; set; }
    public IdentityDocumentKind? IdDocumentKind { get; private set; }
    public string? IdDocumentNumber { get; private set; }
    /// <summary>Agreed to receive the messages of this agency on WhatsApp.</summary>
    public DateTimeOffset? WhatsappAgreedAt { get; set; }
    public DateTimeOffset? AnonymizedAt { get; set; }
    public DateTimeOffset CreatedAt { get; init; }

    public IdentityDocument? Document() => IdDocumentKind is { } kind ? new(kind, IdDocumentNumber!) : null;

    public void Identify(IdentityDocument? document) => (IdDocumentKind, IdDocumentNumber) = (document?.Kind, document?.Number);

    /// <summary>Signed contracts and issued invoices keep their own frozen copy; the customer record forgets.</summary>
    public void Anonymize(DateTimeOffset now)
    {
        UserId = null;
        FullName = "—";
        Email = Phone = Address = City = "";
        BirthDate = LicenseIssuedOn = null;
        LicenseNumber = null;
        WhatsappAgreedAt = null;
        Identify(null);
        AnonymizedAt = now;
    }
}
