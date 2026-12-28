using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fleetly.Domain;
using Fleetly.Domain.Contracts;
using Fleetly.Infrastructure.Persistence;

namespace Fleetly.Infrastructure.Documents;

public static class Fingerprint
{
    public static string Of(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>The fingerprint of what was signed, whatever the layout of the PDF.</summary>
    public static string Of<T>(T content) => Of(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(content, FleetlyDb.Json)));

    public static DocumentFile File(Guid agencyId, Guid? reservationId, DocumentFileKind kind, string contentType, byte[] bytes, DateTimeOffset now) => new()
    {
        AgencyId = agencyId,
        ReservationId = reservationId,
        Kind = kind,
        ContentType = contentType,
        Bytes = bytes,
        Sha256 = Of(bytes),
        CreatedAt = now,
    };
}
