using Fleetly.Domain;
using Fleetly.Domain.Booking;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.Extensions.Options;

namespace Fleetly.Api.Modules.Messages;

/// <summary>Puts a letter in the box, in the transaction of what it announces. It leaves a few seconds after the commit.</summary>
internal sealed class Outbox(FleetlyDb db, IOptions<MessageOptions> options, IOptions<WhatsAppOptions> whatsApp, TimeProvider clock)
{
    private static readonly TimeSpan NewsLife = TimeSpan.FromDays(3);

    /// <summary>A reminder that arrives the next day is worse than none.</summary>
    private static readonly TimeSpan ReminderLife = TimeSpan.FromHours(10);

    public bool IsOpen => options.Value.Enabled;

    public MessageStatus? EmailStatus => IsOpen ? MessageStatus.Waiting : null;

    public MessageStatus? WhatsappStatus => IsOpen && whatsApp.Value.IsConfigured ? MessageStatus.Waiting : null;

    /// <summary>Link: a secret address that is not kept anywhere else.</summary>
    public void ToCustomer(Guid agencyId, Guid messageId, CustomerMessageKind kind, string? link = null)
    {
        if (!IsOpen)
        {
            return;
        }

        var life = kind is CustomerMessageKind.PaymentReminder or CustomerMessageKind.PickupReminder or CustomerMessageKind.ReturnReminder or CustomerMessageKind.Late
            ? ReminderLife
            : NewsLife;
        var data = link is null ? new Dictionary<string, string>() : new() { ["link"] = link };
        Add(OutgoingKind.Customer, MessageChannel.Email, life, data, agencyId: agencyId, messageId: messageId);
        if (whatsApp.Value.IsConfigured)
        {
            Add(OutgoingKind.Customer, MessageChannel.WhatsApp, life, data, agencyId: agencyId, messageId: messageId);
        }
    }

    /// <summary>What the agency must know without watching the screen.</summary>
    public void ToAgency(OutgoingKind kind, Reservation reservation) =>
        Add(kind, MessageChannel.Email, NewsLife, new() { ["reservation"] = reservation.Id.ToString() }, agencyId: reservation.AgencyId);

    public void ToAccount(OutgoingKind kind, AppUser user, TimeSpan life, params (string Key, string Value)[] data) =>
        Add(kind, MessageChannel.Email, life, new([.. data.Select(row => KeyValuePair.Create(row.Key, row.Value)),
            KeyValuePair.Create("name", user.FullName), KeyValuePair.Create("locale", user.Locale)]), user.Email);

    public void ToInvited(AgencyInvitation invitation, string token, string invitedBy, string locale) =>
        Add(OutgoingKind.Invitation, MessageChannel.Email, invitation.ExpiresAt - clock.GetUtcNow(),
            new() { ["token"] = token, ["by"] = invitedBy, ["role"] = invitation.Role.ToString(), ["locale"] = locale }, invitation.Email, invitation.AgencyId);

    private void Add(OutgoingKind kind, MessageChannel channel, TimeSpan life, Dictionary<string, string> data, string recipient = "", Guid? agencyId = null, Guid? messageId = null)
    {
        if (!IsOpen)
        {
            return;
        }

        var now = clock.GetUtcNow();
        db.Outbox.Add(new OutgoingMessage
        {
            AgencyId = agencyId,
            Channel = channel,
            Kind = kind,
            MessageId = messageId,
            Recipient = recipient,
            Data = data,
            NextAttemptAt = now,
            ExpiresAt = now + life,
            CreatedAt = now,
        });
    }
}
