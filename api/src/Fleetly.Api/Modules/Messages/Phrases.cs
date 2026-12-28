using System.Text.RegularExpressions;
using Fleetly.Domain;

namespace Fleetly.Api.Modules.Messages;

/// <summary>One message to a customer, in both languages. {{words}} are replaced by the values of the reservation.</summary>
internal sealed record Phrase(string SubjectFr, string SubjectEn, string Fr, string En)
{
    public string Subject(string locale) => locale == "en" ? SubjectEn : SubjectFr;

    public string Body(string locale) => locale == "en" ? En : Fr;
}

/// <summary>
/// The words of every message sent to a customer. E-mail, WhatsApp and the text that an employee copies share them, so
/// that they never say different things. The WhatsApp templates to submit to Meta are written from here too.
/// </summary>
internal static partial class Phrases
{
    public static IReadOnlyDictionary<CustomerMessageKind, Phrase> All { get; } = new Dictionary<CustomerMessageKind, Phrase>
    {
        [CustomerMessageKind.Requested] = new(
            "Votre demande {{code}} chez {{agency}}", "Your request {{code}} at {{agency}}",
            "Bonjour {{customer}}, votre demande {{code}} chez {{agency}} est enregistrée : {{car}}, du {{start}} au {{end}}. Pour la confirmer, payez {{amount}} avant le {{deadline}}, {{how}}. À bientôt.",
            "Hello {{customer}}, your request {{code}} at {{agency}} is saved: {{car}}, from {{start}} to {{end}}. To confirm it, pay {{amount}} before {{deadline}}, {{how}}. See you soon."),
        [CustomerMessageKind.PaymentReminder] = new(
            "Il reste {{amount}} à payer pour confirmer {{code}}", "{{amount}} left to pay to confirm {{code}}",
            "Bonjour {{customer}}, la voiture {{car}} vous attend chez {{agency}} jusqu'au {{deadline}}. Il reste {{amount}} à payer pour confirmer la demande {{code}}, {{how}}. Ensuite, elle sera proposée à d'autres.",
            "Hello {{customer}}, the {{car}} is waiting for you at {{agency}} until {{deadline}}. {{amount}} is left to pay to confirm the request {{code}}, {{how}}. After that, it will be offered to others."),
        [CustomerMessageKind.PaymentReceived] = new(
            "Paiement reçu pour {{code}}", "Payment received for {{code}}",
            "Bonjour {{customer}}, {{agency}} a bien reçu {{amount}} pour la réservation {{code}}. Reste à payer : {{balance}}. Merci.",
            "Hello {{customer}}, {{agency}} received {{amount}} for the reservation {{code}}. Left to pay: {{balance}}. Thank you."),
        [CustomerMessageKind.PaidTooLate] = new(
            "Votre paiement pour {{code}} vous sera rendu", "Your payment for {{code}} will be given back",
            "Bonjour {{customer}}, {{agency}} a bien reçu {{amount}} pour la demande {{code}}, mais elle n'est plus valable. L'agence vous rend cette somme : appelez le {{phone}} pour choisir comment.",
            "Hello {{customer}}, {{agency}} received {{amount}} for the request {{code}}, but it is no longer valid. The agency gives this amount back: call {{phone}} to choose how."),
        [CustomerMessageKind.Refunded] = new(
            "{{agency}} vous a rendu {{amount}}", "{{agency}} gave you back {{amount}}",
            "Bonjour {{customer}}, {{agency}} vous a rendu {{amount}} {{method}} pour la réservation {{code}}. Merci.",
            "Hello {{customer}}, {{agency}} gave you back {{amount}} {{method}} for the reservation {{code}}. Thank you."),
        [CustomerMessageKind.Confirmed] = new(
            "Réservation {{code}} confirmée", "Reservation {{code}} confirmed",
            "Bonjour {{customer}}, votre réservation {{code}} chez {{agency}} est confirmée : {{car}}, du {{start}} au {{end}}. Reste à payer au départ : {{balance}}. Apportez votre permis et votre pièce d'identité.",
            "Hello {{customer}}, your reservation {{code}} at {{agency}} is confirmed: {{car}}, from {{start}} to {{end}}. Left to pay at departure: {{balance}}. Bring your driving licence and your identity document."),
        [CustomerMessageKind.Expired] = new(
            "Votre demande {{code}} n'est plus valable", "Your request {{code}} is no longer valid",
            "Bonjour {{customer}}, votre demande {{code}} chez {{agency}} n'a pas été payée à temps : la voiture est de nouveau proposée. Vous pouvez refaire une demande quand vous voulez. Si vous avez déjà payé, appelez le {{phone}} sans attendre.",
            "Hello {{customer}}, your request {{code}} at {{agency}} was not paid in time: the car is offered again. You can make a new request whenever you like. If you have already paid, call {{phone}} now."),
        [CustomerMessageKind.VehicleChanged] = new(
            "Une autre voiture pour {{code}}", "Another car for {{code}}",
            "Bonjour {{customer}}, pour votre réservation {{code}}, {{agency}} remplace la voiture {{from}} par celle-ci : {{to}}. Le prix et la caution ne changent pas. Une question ? Appelez le {{phone}} pendant les heures d'ouverture.",
            "Hello {{customer}}, for your reservation {{code}}, {{agency}} replaces the {{from}} with this car: {{to}}. The price and the deposit do not change. Any question? Call {{phone}} during opening hours."),
        [CustomerMessageKind.CancelledByAgency] = new(
            "{{agency}} a annulé votre réservation {{code}}", "{{agency}} cancelled your reservation {{code}}",
            "Bonjour {{customer}}, {{agency}} a dû annuler votre réservation {{code}} du {{start}}. Raison : {{reason}}. Montant à vous rendre : {{refund}}. Pour en parler, appelez le {{phone}} pendant les heures d'ouverture.",
            "Hello {{customer}}, {{agency}} had to cancel your reservation {{code}} of {{start}}. Reason: {{reason}}. Amount to give back to you: {{refund}}. To talk about it, call {{phone}} during opening hours."),
        [CustomerMessageKind.CancelledByCustomer] = new(
            "Réservation {{code}} annulée", "Reservation {{code}} cancelled",
            "Bonjour {{customer}}, votre annulation de la réservation {{code}} chez {{agency}} est enregistrée. Montant à vous rendre : {{refund}}. À bientôt.",
            "Hello {{customer}}, your cancellation of the reservation {{code}} at {{agency}} is saved. Amount to give back to you: {{refund}}. See you soon."),
        [CustomerMessageKind.ContractSent] = new(
            "Votre contrat de location {{code}}", "Your rental contract {{code}}",
            "Bonjour {{customer}}, votre contrat de location {{code}} avec {{agency}} est prêt à lire et à imprimer. Vérifiez vos informations avant votre venue le {{start}}, puis signez-le à l'agence.",
            "Hello {{customer}}, your rental contract {{code}} with {{agency}} is ready to read and print. Check your details before you come on {{start}}, then sign it at the agency."),
        [CustomerMessageKind.PickupReminder] = new(
            "Votre voiture vous attend : {{start}}", "Your car is waiting for you: {{start}}",
            "Bonjour {{customer}}, votre voiture vous attend chez {{agency}} le {{start}} : {{car}}, réservation {{code}}. Reste à payer : {{balance}}, plus la caution de {{deposit}}. Apportez votre permis et votre pièce d'identité. Adresse : {{place}}. Bonne route.",
            "Hello {{customer}}, your car is waiting for you at {{agency}} on {{start}}: {{car}}, reservation {{code}}. Left to pay: {{balance}}, plus the deposit of {{deposit}}. Bring your driving licence and your identity document. Address: {{place}}. Have a good trip."),
        [CustomerMessageKind.ReturnReminder] = new(
            "Retour de la voiture : {{end}}", "Return of the car: {{end}}",
            "Bonjour {{customer}}, la voiture {{car}} est attendue chez {{agency}} le {{end}}, avec le même niveau de carburant qu'au départ. Pour la garder plus longtemps, appelez le {{phone}} avant cette date.",
            "Hello {{customer}}, the {{car}} is expected at {{agency}} on {{end}}, with the same fuel level as at departure. To keep it longer, call {{phone}} before that date."),
        [CustomerMessageKind.Late] = new(
            "La voiture devait revenir : {{end}}", "The car was due back: {{end}}",
            "Bonjour {{customer}}, la voiture {{car}} devait revenir chez {{agency}} le {{end}}. Appelez le {{phone}} tout de suite pour prolonger la location ou annoncer votre heure d'arrivée. Chaque jour commencé est compté.",
            "Hello {{customer}}, the {{car}} was due back at {{agency}} on {{end}}. Call {{phone}} now to extend the rental or to give your time of arrival. Every day started is charged."),
        [CustomerMessageKind.Extended] = new(
            "Location {{code}} prolongée", "Rental {{code}} extended",
            "Bonjour {{customer}}, votre location {{code}} chez {{agency}} est prolongée. Nouveau retour : {{end}}. Reste à payer : {{balance}}. Bonne route.",
            "Hello {{customer}}, your rental {{code}} at {{agency}} is extended. New return: {{end}}. Left to pay: {{balance}}. Have a good trip."),
        [CustomerMessageKind.Closed] = new(
            "Merci, la location {{code}} est terminée", "Thank you, the rental {{code}} is over",
            "Bonjour {{customer}}, la voiture est bien revenue chez {{agency}} et la location {{code}} est terminée. Reste à payer : {{balance}}. Merci et à bientôt.",
            "Hello {{customer}}, the car is back at {{agency}} and the rental {{code}} is over. Left to pay: {{balance}}. Thank you and see you soon."),
    };

    public static string Fill(string text, IReadOnlyDictionary<string, string> values) =>
        Word().Replace(text, match => values.GetValueOrDefault(match.Groups[1].Value, "—"));

    /// <summary>The names used by a text, in their order of appearance.</summary>
    public static IReadOnlyList<string> Words(string text) => [.. Word().Matches(text).Select(match => match.Groups[1].Value).Distinct()];

    [GeneratedRegex(@"\{\{(\w+)\}\}")]
    private static partial Regex Word();
}
