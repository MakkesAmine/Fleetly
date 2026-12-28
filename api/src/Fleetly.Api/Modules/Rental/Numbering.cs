using System.Security.Cryptography;
using Fleetly.Domain;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Rental;

internal static class Numbering
{
    private const string Letters = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ"; // no 0/O nor 1/I

    /// <summary>
    /// The next number of the year for this agency. The counter row stays locked until the transaction ends: two
    /// documents issued at once wait for each other, and a failed one gives its number back.
    /// </summary>
    public static async Task<string> NextAsync(this FleetlyDb db, NumberedDocument kind, int year, CancellationToken cancellationToken)
    {
        var name = kind.ToString();
        var number = (await db.Database.SqlQuery<int>($"SELECT fleetly.next_document_number({name}, {year}) AS \"Value\"")
            .ToListAsync(cancellationToken))[0];
        var prefix = kind switch { NumberedDocument.Contract => "C", NumberedDocument.Invoice => "F", _ => "A" };
        return $"{prefix}-{year}-{number:00000}";
    }

    /// <summary>A short code to say on the phone. Random: it does not tell how many bookings the agency has.</summary>
    public static string ReservationCode() => "R-" + RandomNumberGenerator.GetString(Letters, 7);
}
