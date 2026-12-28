using System.Text.Json.Serialization;
using Fleetly.Domain.Money;
using Fleetly.Domain.People;

namespace Fleetly.Domain.Contracts;

public sealed class TermsVersion
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public int Version { get; init; }
    public required string BodyFr { get; init; }
    public required string BodyEn { get; init; }
    public DateTimeOffset CreatedAt { get; init; }

    public string BodyIn(string locale) => locale == "en" ? BodyEn : BodyFr;
}

public sealed class DocumentFile
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid? ReservationId { get; init; }
    public DocumentFileKind Kind { get; init; }
    public required string ContentType { get; init; }
    public required string Sha256 { get; init; }
    public required byte[] Bytes { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed record PartySnapshot(
    string Name, string Address, string City, string? TaxId, string Phone, string Email,
    // Left out for a real agency, and in the papers signed before it existed: their fingerprint stays the same.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Demo = false);

public sealed record DriverSnapshot(
    string FullName, DateOnly BirthDate, string LicenseNumber, DateOnly LicenseIssuedOn, bool IsMain, IdentityDocument? Document);

public sealed record VehicleSnapshot(string Name, string Plate, FuelType Fuel, Gearbox Gearbox, int Seats, int? ModelYear);

/// <summary>What the employee writes in the contract before the signature, besides the booking itself.</summary>
public sealed record ContractForm(
    string PickupPlace, string ReturnPlace, string LocalAddress, DepositMethod DepositMethod, IReadOnlyList<CarEquipment> Equipment, string SpecialTerms)
{
    /// <summary>Everything a car normally carries: the employee removes what is missing.</summary>
    public static ContractForm Default(Agency agency, FuelType fuel)
    {
        var desk = $"{agency.Address}, {agency.City}";
        return new(desk, desk, "", DepositMethod.Card,
            [.. Enum.GetValues<CarEquipment>().Where(item => item != CarEquipment.ChildSeat && (item != CarEquipment.ChargingCable || fuel == FuelType.Electric))], "");
    }
}

public sealed record DamageSnapshot(DamageKind Kind, CarZone Zone, double X, double Y);

public sealed record DepartureSnapshot(
    DateTimeOffset At, int OdometerKm, int FuelEighths, IReadOnlyList<DamageSnapshot> Damages, string Note);

/// <summary>Everything the customer signs, copied at that moment. Its fingerprint proves that nothing moved since.</summary>
public sealed record ContractContent(
    string Number, string ReservationCode, string Locale, string TimeZone, PartySnapshot Agency, PartySnapshot Customer,
    IReadOnlyList<DriverSnapshot> Drivers, VehicleSnapshot Vehicle, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    PriceQuote Price, long DepositMillimes, ContractForm Form, DepartureSnapshot Departure, int TermsVersion, string Terms,
    DateTimeOffset SignedAt, SignatureMethod SignatureMethod, string SignedForAgency,
    // Left out when empty, so that the fingerprint of the contracts signed before it existed stays the same.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ReceivedMillimes = null);

public sealed record AmendmentContent(
    string ContractNumber, int Sequence, AmendmentKind Kind, string Locale, string TimeZone, PartySnapshot Agency, string Customer,
    DateTimeOffset SignedAt, SignatureMethod SignatureMethod, string SignedForAgency,
    DateTimeOffset? PreviousEnd, DateTimeOffset? NewEnd, PriceQuote? Price,
    VehicleSnapshot? PreviousVehicle, VehicleSnapshot? NewVehicle, int? OdometerKm, int? FuelEighths,
    DriverSnapshot? Driver);

public sealed class RentalContract
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid ReservationId { get; init; }
    public ContractStatus Status { get; private set; } = ContractStatus.Draft;
    public string? Number { get; private set; }
    public Guid TermsVersionId { get; private set; }
    public ContractForm? Form { get; private set; }
    public ContractContent? Content { get; private set; }
    public string? ContentSha256 { get; private set; }
    public Guid? PdfFileId { get; private set; }
    public Guid? SignatureFileId { get; private set; }
    public SignatureMethod? SignatureMethod { get; private set; }
    public DateTimeOffset? SignedAt { get; private set; }
    public Guid? SignedBy { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; init; }

    public static RentalContract Draft(Guid agencyId, Guid reservationId, Guid termsVersionId, DateTimeOffset now) => new()
    {
        AgencyId = agencyId,
        ReservationId = reservationId,
        TermsVersionId = termsVersionId,
        CreatedAt = now,
    };

    public void Fill(ContractForm form)
    {
        if (Status != ContractStatus.Draft)
        {
            throw new BusinessRuleException("DOCUMENT_FROZEN", "The contract is signed.");
        }

        Form = form;
    }

    public void Sign(ContractContent content, string sha256, Guid termsVersionId, Guid pdfFileId, Guid? signatureFileId, Guid signedBy)
    {
        if (Status != ContractStatus.Draft)
        {
            throw new BusinessRuleException("CONTRACT_NOT_DRAFT", "Only a draft can be signed.");
        }

        Status = ContractStatus.Signed;
        Number = content.Number;
        TermsVersionId = termsVersionId;
        Content = content;
        Form = content.Form;
        ContentSha256 = sha256;
        PdfFileId = pdfFileId;
        SignatureFileId = signatureFileId;
        SignatureMethod = content.SignatureMethod;
        SignedAt = content.SignedAt;
        SignedBy = signedBy;
    }

    public void Close(DateTimeOffset now)
    {
        if (Status != ContractStatus.Signed)
        {
            throw new BusinessRuleException("CONTRACT_NOT_SIGNED", "Only a signed contract can be closed.");
        }

        Status = ContractStatus.Closed;
        ClosedAt = now;
    }

    public void Void()
    {
        if (Status == ContractStatus.Draft)
        {
            Status = ContractStatus.Void;
        }
    }
}

/// <summary>A link sent to the customer: it opens the draft, then the signed contract.</summary>
public sealed class ContractLink
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid ReservationId { get; init; }
    public required string TokenHash { get; init; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? OpenedAt { get; set; }
    public Guid? CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class ContractAmendment
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid ContractId { get; init; }
    public int Sequence { get; init; }
    public AmendmentKind Kind { get; init; }
    public required AmendmentContent Content { get; init; }
    public required string ContentSha256 { get; init; }
    public Guid PdfFileId { get; init; }
    public Guid? SignatureFileId { get; init; }
    public SignatureMethod SignatureMethod { get; init; }
    public DateTimeOffset SignedAt { get; init; }
    public Guid? SignedBy { get; init; }
}

public sealed class Handover
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid ReservationId { get; init; }
    public Guid VehicleId { get; init; }
    public HandoverDirection Direction { get; init; }
    public DateTimeOffset At { get; init; }
    public int OdometerKm { get; init; }
    public int FuelEighths { get; init; }
    public string Note { get; init; } = "";
    public Guid? ByUser { get; init; }
}

public sealed class Invoice
{
    public Guid AgencyId { get; init; }
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public InvoiceKind Kind { get; init; }
    public required string Number { get; init; }
    public Guid ReservationId { get; init; }
    public Guid CustomerId { get; init; }
    public Guid? RelatedInvoiceId { get; init; }
    public required PartySnapshot Seller { get; init; }
    public required PartySnapshot Buyer { get; init; }
    public string Locale { get; init; } = "fr";
    public long NetMillimes { get; init; }
    public long LevyMillimes { get; init; }
    public long VatMillimes { get; init; }
    public long StampMillimes { get; init; }
    public long TotalMillimes { get; init; }
    public DateTimeOffset IssuedAt { get; init; }
    public Guid PdfFileId { get; init; }
    public List<InvoiceLine> Lines { get; init; } = [];
}

public sealed class InvoiceLine
{
    public Guid AgencyId { get; init; }
    public Guid InvoiceId { get; init; }
    public int Position { get; init; }
    public InvoiceLineCode Code { get; init; }
    public int Quantity { get; init; }
    public long UnitMillimes { get; init; }
    public long NetMillimes { get; init; }
    public int VatRateBp { get; init; }
}
