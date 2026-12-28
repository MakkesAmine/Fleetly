using Fleetly.Domain;
using Fleetly.Domain.Money;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Fleetly.Api.Modules.Messages;

/// <summary>Writes a letter at the moment it leaves, from what the database says then.</summary>
internal sealed class LetterWriter(FleetlyDb db, IOptions<SiteOptions> site)
{
    /// <summary>The team reads French: it is the language of the papers of a Tunisian agency.</summary>
    private const string OfficeLocale = "fr";

    /// <summary>For an account, without any agency.</summary>
    public Letter ToAccount(OutgoingMessage message)
    {
        var data = message.Data;
        var english = data.GetValueOrDefault("locale") == "en";
        string T(string fr, string en) => english ? en : fr;
        var hello = T($"Bonjour {data.GetValueOrDefault("name")},", $"Hello {data.GetValueOrDefault("name")},");
        var ignore = T("Vous n'avez rien demandé ? Ignorez ce message : rien ne change sans vous.", "You did not ask for this? Ignore this message: nothing changes without you.");
        Letter Write(string subject, string[] paragraphs, (string, string)[] facts, (string, string)? button) =>
            new(english ? "en" : "fr", "Fleetly", null, message.Recipient, subject, [hello, .. paragraphs], facts, button, ignore);

        return message.Kind switch
        {
            OutgoingKind.ConfirmEmail => Write(
                T($"{data["code"]} est votre code Fleetly", $"{data["code"]} is your Fleetly code"),
                [T("Écrivez ce code sur le site pour confirmer votre adresse. Il est valable 15 minutes.", "Type this code on the site to confirm your address. It is valid for 15 minutes.")],
                [(T("Votre code", "Your code"), data["code"])], null),
            OutgoingKind.ResetPassword => Write(
                T("Choisir un nouveau mot de passe", "Choose a new password"),
                [T("Ouvrez ce lien pour choisir un nouveau mot de passe. Il est valable une heure et ne sert qu'une fois.", "Open this link to choose a new password. It is valid for one hour and works once.")],
                [], (T("Choisir un mot de passe", "Choose a password"), site.Value.Address($"/reset/{data["token"]}"))),
            OutgoingKind.PasswordChanged => Write(
                T("Votre mot de passe a changé", "Your password was changed"),
                [T("Le mot de passe de votre compte vient de changer, et les autres appareils sont déconnectés. Si ce n'est pas vous, choisissez-en un nouveau tout de suite.",
                    "The password of your account was just changed, and the other devices are signed out. If it was not you, choose a new one now.")],
                [], (T("Ce n'est pas moi", "It was not me"), site.Value.Address("/forgot-password"))),
            _ => throw new InvalidOperationException($"{message.Kind} is not about an account."),
        };
    }

    /// <summary>Null when the person can no longer be reached: their record was erased, for example.</summary>
    public async Task<(CustomerCase Case, CustomerMessageKind Kind, Dictionary<string, string> Values)?> OpenCaseAsync(OutgoingMessage message, CancellationToken ct)
    {
        var told = await db.Messages.SingleAsync(row => row.Id == message.MessageId, ct);
        var about = await CustomerCase.LoadAsync(db, message.AgencyId!.Value, told.ReservationId, ct);
        return about.Customer.AnonymizedAt is null ? (about, told.Kind, about.Values(told.Kind, told.Details)) : null;
    }

    public Letter ToCustomer(CustomerCase about, CustomerMessageKind kind, Dictionary<string, string> values, string? link)
    {
        var (agency, reservation, texts) = (about.Agency, about.Reservation, about.Texts);
        var phrase = Phrases.All[kind];
        var facts = new List<(string, string)>();
        if (kind is CustomerMessageKind.Requested or CustomerMessageKind.PaymentReminder)
        {
            facts.Add((texts["À payer pour confirmer", "To pay to confirm"], values["amount"]));
            facts.Add((texts["Avant le", "Before"], values["deadline"]));
            if (reservation.PaymentWay == PaymentWay.Transfer && about.Bank is { } bank)
            {
                facts.Add((texts["Banque", "Bank"], bank.BankName));
                facts.Add((texts["Titulaire", "Account holder"], bank.Holder));
                facts.Add(("RIB", CustomerCase.Spaced(bank.Rib)));
                facts.Add(("IBAN", Rib.Iban(bank.Rib)));
                facts.Add((texts["Motif du virement", "Reason of the transfer"], reservation.Code));
            }
        }

        if (kind is CustomerMessageKind.Requested or CustomerMessageKind.Confirmed or CustomerMessageKind.PickupReminder)
        {
            facts.Add((texts["Prix total", "Total price"], texts.Dinars(reservation.TotalMillimes)));
            facts.Add((texts["Caution, rendue au retour", "Deposit, returned with the car"], values["deposit"]));
            facts.Add((texts["Adresse", "Address"], values["place"]));
        }

        // The page of a reservation belongs to an account: a customer met at the desk has none.
        (string, string)? button = link is not null
            ? (texts["Lire mon contrat", "Read my contract"], site.Value.Address(link))
            : about.Customer.UserId is not null
                ? (texts["Voir ma réservation", "See my reservation"], site.Value.Address($"/a/{agency.Slug}/me/{reservation.Id}"))
                : null;
        return new(reservation.Locale, agency.Name, agency.Email, about.Customer.Email, Phrases.Fill(phrase.Subject(reservation.Locale), values),
            [Phrases.Fill(phrase.Body(reservation.Locale), values)], facts, button,
            texts[$"{agency.LegalName}, {agency.Address}, {agency.City}. Téléphone : {agency.Phone}. Répondez à ce message pour écrire à l'agence.",
                $"{agency.LegalName}, {agency.Address}, {agency.City}. Phone: {agency.Phone}. Answer this message to write to the agency."]);
    }

    public async Task<Letter> ToInvitedAsync(OutgoingMessage message, CancellationToken ct)
    {
        var data = message.Data;
        var english = data.GetValueOrDefault("locale") == "en";
        string T(string fr, string en) => english ? en : fr;
        var agency = await db.Agencies.SingleAsync(row => row.Id == message.AgencyId, ct);
        var role = data["role"] == nameof(MemberRole.Admin) ? T("administrateur", "administrator") : T("employé", "employee");
        return new(english ? "en" : "fr", agency.Name, agency.Email, message.Recipient,
            T($"{agency.Name} vous invite dans son équipe", $"{agency.Name} invites you to join its team"),
            [T("Bonjour,", "Hello,"),
                T($"{data["by"]} vous invite à rejoindre l'équipe de {agency.Name} sur Fleetly, avec le rôle {role}. Le lien est valable 7 jours, pour cette adresse seulement.",
                    $"{data["by"]} invites you to join the team of {agency.Name} on Fleetly, as {role}. The link is valid for 7 days, for this address only.")],
            [], (T("Rejoindre l'équipe", "Join the team"), site.Value.Address($"/invitation/{data["token"]}")),
            T("Vous ne connaissez pas cette agence ? Ignorez ce message.", "You do not know this agency? Ignore this message."));
    }

    public async Task<Letter> ToAgencyAsync(OutgoingMessage message, CancellationToken ct)
    {
        var about = await CustomerCase.LoadAsync(db, message.AgencyId!.Value, Guid.Parse(message.Data["reservation"]), ct);
        var (agency, reservation, customer) = (about.Agency, about.Reservation, about.Customer);
        var texts = new Fleetly.Infrastructure.Documents.DocumentTexts(OfficeLocale, agency.TimeZone);
        var advance = texts.Dinars(reservation.AdvanceMillimes);
        var (subject, sentence) = message.Kind switch
        {
            OutgoingKind.NewBooking => ($"Nouvelle demande {reservation.Code} : {about.Car}",
                $"{customer.FullName} demande la voiture {about.Car}. Elle est gardée jusqu'au {texts.Moment(reservation.ExpiresAt!.Value)}, le temps de recevoir {advance} {(reservation.PaymentWay == PaymentWay.Transfer ? "par virement" : "à l'agence")}."),
            OutgoingKind.TransferDeclared => ($"Virement annoncé pour {reservation.Code} : {advance}",
                $"{customer.FullName} dit avoir viré {advance}, référence « {reservation.TransferReference} ». Vérifiez votre compte, puis enregistrez le paiement : la réservation sera confirmée."),
            _ => ($"{customer.FullName} a annulé {reservation.Code}",
                $"{customer.FullName} a annulé sa réservation. La voiture {about.Car} est de nouveau libre. À rendre au client : {texts.Dinars(Math.Max(0, -about.Account.BalanceMillimes))}."),
        };
        return new(OfficeLocale, "Fleetly", null, agency.Email, subject, [sentence],
            [("Client", customer.FullName), ("Téléphone", customer.Phone), ("Départ", texts.Moment(reservation.StartsAt)), ("Retour", texts.Moment(reservation.EndsAt)),
                ("Prix total", texts.Dinars(reservation.TotalMillimes))],
            ("Ouvrir la réservation", site.Value.Address($"/office/{agency.Slug}/reservations/{reservation.Id}")),
            $"Envoyé à l'adresse de {agency.Name}, à changer dans les réglages de l'agence.");
    }
}
