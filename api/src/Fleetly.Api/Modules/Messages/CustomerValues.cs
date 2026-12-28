using System.Globalization;
using Fleetly.Domain;
using Fleetly.Domain.Booking;
using Fleetly.Domain.Money;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Documents;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Messages;

/// <summary>A reservation seen by the messages: everything they may talk about, as it is now.</summary>
internal sealed record CustomerCase(
    Agency Agency, Reservation Reservation, Customer Customer, string Car, ReservationAccount Account, AgencyBank? Bank)
{
    public DocumentTexts Texts { get; } = new(Reservation.Locale, Agency.TimeZone);

    public static async Task<CustomerCase> LoadAsync(FleetlyDb db, Guid agencyId, Guid reservationId, CancellationToken ct)
    {
        var agency = await db.Agencies.SingleAsync(row => row.Id == agencyId, ct);
        var found = await (from reservation in db.Reservations
                           where reservation.Id == reservationId
                           join customer in db.Customers on reservation.CustomerId equals customer.Id
                           join vehicle in db.Vehicles on reservation.VehicleId equals vehicle.Id
                           join account in db.Accounts on reservation.Id equals account.ReservationId
                           select new { reservation, customer, vehicle.Name, account }).SingleAsync(ct);
        return new(agency, found.reservation, found.customer, found.Name, found.account, await db.Banks.SingleOrDefaultAsync(ct));
    }

    /// <summary>What replaces the {{words}} of a phrase. Details: what was written when the message was created.</summary>
    public Dictionary<string, string> Values(CustomerMessageKind kind, IReadOnlyDictionary<string, string> details)
    {
        var texts = Texts;
        var waiting = Reservation.AdvanceMillimes - Account.ReceivedMillimes;
        return new()
        {
            ["customer"] = Customer.FullName,
            ["agency"] = Agency.Name,
            ["phone"] = Agency.Phone,
            ["place"] = $"{Agency.Address}, {Agency.City}",
            ["code"] = Reservation.Code,
            ["car"] = Car,
            ["start"] = texts.Moment(Reservation.StartsAt),
            ["end"] = texts.Moment(details.TryGetValue("end", out var end)
                ? DateTimeOffset.Parse(end, CultureInfo.InvariantCulture)
                : Reservation.EndsAt),
            ["deadline"] = Reservation.ExpiresAt is { } deadline ? texts.Moment(deadline) : "—",
            ["amount"] = kind is CustomerMessageKind.Requested or CustomerMessageKind.PaymentReminder
                ? texts.Dinars(waiting > 0 ? waiting : Reservation.AdvanceMillimes)
                : Amount("amount"),
            ["refund"] = Amount("refund"),
            ["balance"] = texts.Dinars(Math.Max(0, Account.BalanceMillimes)),
            ["deposit"] = texts.Dinars(Reservation.DepositMillimes),
            ["how"] = How(),
            ["method"] = Method(details.GetValueOrDefault("method", "")),
            ["reason"] = details.GetValueOrDefault("reason", "—").Trim().TrimEnd('.'),
            ["from"] = details.GetValueOrDefault("from", "—"),
            ["to"] = details.GetValueOrDefault("to", Car),
        };

        string Amount(string key) => texts.Dinars(details.TryGetValue(key, out var text) ? long.Parse(text, CultureInfo.InvariantCulture) : 0);
    }

    public string Sentence(CustomerMessageKind kind, IReadOnlyDictionary<string, string> details) =>
        Phrases.Fill(Phrases.All[kind].Body(Reservation.Locale), Values(kind, details));

    private string How() => Reservation.PaymentWay == PaymentWay.Transfer && Bank is { } bank
        ? Texts[$"par virement à {bank.Holder} ({bank.BankName}), RIB {Spaced(bank.Rib)}, avec {Reservation.Code} comme motif",
            $"by bank transfer to {bank.Holder} ({bank.BankName}), IBAN {Rib.Iban(bank.Rib)}, with {Reservation.Code} as the reason"]
        : Texts[$"à l'agence, {Agency.Address}, {Agency.City}", $"at the agency, {Agency.Address}, {Agency.City}"];

    private string Method(string method) => method switch
    {
        nameof(PaymentMethod.Cash) => Texts["en espèces", "in cash"],
        nameof(PaymentMethod.Card) => Texts["par carte", "by card"],
        nameof(PaymentMethod.Cheque) => Texts["par chèque", "by cheque"],
        nameof(PaymentMethod.BankTransfer) => Texts["par virement", "by bank transfer"],
        _ => "",
    };

    /// <summary>Bank, branch, account and key, the way it is printed in Tunisia.</summary>
    public static string Spaced(string rib) => $"{rib[..2]} {rib[2..5]} {rib[5..18]} {rib[18..]}";
}
