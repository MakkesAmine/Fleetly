using Fleetly.Domain;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Fleetly.Api.Modules.Messages;

/// <summary>
/// Empties the outbox. Each message is taken by one server at a time, sent outside any transaction, then marked. If the
/// server stops in between, it leaves again two minutes later: at least once, never lost.
/// </summary>
internal sealed partial class MessageSender(
    FleetlyDb db, TenantSession session, LetterWriter writer, IMailTransport mail, WhatsAppClient whatsApp,
    IOptions<EmailOptions> email, TimeProvider clock, ILogger<MessageSender> logger)
{
    private const int Batch = 20;

    /// <summary>Longer than the slowest answer of a mail service.</summary>
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    private static readonly TimeSpan[] Pauses =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2), TimeSpan.FromHours(6)];

    /// <summary>Names reserved for tests and examples: no mailbox can exist there.</summary>
    private static readonly string[] Reserved = [".test", ".example", ".invalid", ".localhost", "example.com", "example.net", "example.org"];

    public async Task<int> SendDueAsync(CancellationToken ct)
    {
        var due = await TakeAsync(ct);
        foreach (var message in due)
        {
            ct.ThrowIfCancellationRequested();
            await SendAsync(message, ct);
            db.ChangeTracker.Clear();
        }

        return due.Count;
    }

    private async Task<List<OutgoingMessage>> TakeAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var lease = now + Lease;
        await session.OpenSenderAsync(ct);
        var taken = await db.Outbox.FromSql($"""
            UPDATE fleetly.outgoing_message SET attempts = attempts + 1, next_attempt_at = {lease}
            WHERE id IN (SELECT id FROM fleetly.outgoing_message WHERE status = 'Waiting' AND next_attempt_at <= {now}
              ORDER BY next_attempt_at, id LIMIT {Batch} FOR UPDATE SKIP LOCKED)
            RETURNING *
            """).ToListAsync(ct);
        await session.CommitAsync(ct);
        return [.. taken.OrderBy(row => row.CreatedAt).ThenBy(row => row.Id)];
    }

    private async Task SendAsync(OutgoingMessage message, CancellationToken ct)
    {
        try
        {
            if (message.ExpiresAt <= clock.GetUtcNow())
            {
                await MarkAsync(message, MessageStatus.Failed, "", "Too old.", ct);
                return;
            }

            var provider = message.Channel == MessageChannel.Email ? await SendEmailAsync(message, ct) : await SendWhatsAppAsync(message, ct);
            await MarkAsync(message, provider is null ? MessageStatus.Skipped : MessageStatus.Sent, provider ?? "", "", ct);
        }
        catch (RefusedMessageException refusal)
        {
            Refused(message.Id, message.Kind, refusal.Message);
            await MarkAsync(message, MessageStatus.Failed, "", refusal.Message, ct);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // Unknown errors are treated as passing ones: six tries, then the reason stays written.
            await session.RollbackAsync();
            var last = message.Attempts > Pauses.Length;
            Delayed(error, message.Id, message.Kind, message.Attempts);
            if (last)
            {
                await MarkAsync(message, MessageStatus.Failed, "", error is DelayedMessageException ? error.Message : error.GetType().Name, ct);
            }
            else
            {
                await PostponeAsync(message, error is DelayedMessageException ? error.Message : error.GetType().Name, ct);
            }
        }
    }

    /// <summary>Null: there is nobody to write to.</summary>
    private async Task<string?> SendEmailAsync(OutgoingMessage message, CancellationToken ct)
    {
        var letter = await WriteAsync(message, ct);
        return letter is null || !CanExist(letter.Recipient) ? null : await mail.SendAsync(letter, ct);
    }

    private async Task<Letter?> WriteAsync(OutgoingMessage message, CancellationToken ct)
    {
        if (message.AgencyId is not { } agencyId)
        {
            return writer.ToAccount(message);
        }

        await session.OpenSystemAsync(agencyId, ct);
        var letter = message.Kind switch
        {
            OutgoingKind.Customer => await writer.OpenCaseAsync(message, ct) is { } found
                ? writer.ToCustomer(found.Case, found.Kind, found.Values, message.Data.GetValueOrDefault("link"))
                : null,
            OutgoingKind.Invitation => await writer.ToInvitedAsync(message, ct),
            _ => await writer.ToAgencyAsync(message, ct),
        };
        await session.CommitAsync(ct); // the mail service answers in its own time: no transaction waits for it
        return letter;
    }

    private async Task<string?> SendWhatsAppAsync(OutgoingMessage message, CancellationToken ct)
    {
        await session.OpenSystemAsync(message.AgencyId!.Value, ct);
        var found = await writer.OpenCaseAsync(message, ct);
        await session.CommitAsync(ct);
        return found is { } about && about.Case.Customer.WhatsappAgreedAt is not null && WhatsAppClient.Number(about.Case.Customer.Phone) is { } number
            ? await whatsApp.SendAsync(number, about.Kind, about.Case.Reservation.Locale, about.Values, message.Data.GetValueOrDefault("link"), ct)
            : null;
    }

    private bool CanExist(string address) => address.Contains('@', StringComparison.Ordinal)
        && (email.Value.AllowReserved || !Array.Exists(Reserved, name => address.EndsWith(name, StringComparison.OrdinalIgnoreCase)));

    private async Task MarkAsync(OutgoingMessage message, MessageStatus status, string provider, string reason, CancellationToken ct)
    {
        if (message is { AgencyId: { } agencyId, MessageId: { } messageId })
        {
            // The team sees in the reservation whether the customer was reached.
            await session.OpenSystemAsync(agencyId, ct);
            var row = db.Messages.Where(told => told.Id == messageId);
            await (message.Channel == MessageChannel.Email
                ? row.ExecuteUpdateAsync(set => set.SetProperty(told => told.EmailStatus, status), ct)
                : row.ExecuteUpdateAsync(set => set.SetProperty(told => told.WhatsappStatus, status), ct));
            await session.ActAsSenderAsync(ct);
        }
        else
        {
            await session.OpenSenderAsync(ct);
        }

        DateTimeOffset? sentAt = status == MessageStatus.Sent ? clock.GetUtcNow() : null;
        await db.Outbox.Where(row => row.Id == message.Id).ExecuteUpdateAsync(set => set
            .SetProperty(row => row.Status, status)
            .SetProperty(row => row.SentAt, sentAt)
            .SetProperty(row => row.ProviderId, provider)
            .SetProperty(row => row.LastError, reason)
            .SetProperty(row => row.Data, new Dictionary<string, string>()), ct); // the codes and the links do not stay
        await session.CommitAsync(ct);
    }

    private async Task PostponeAsync(OutgoingMessage message, string reason, CancellationToken ct)
    {
        var next = clock.GetUtcNow() + Pauses[Math.Min(message.Attempts, Pauses.Length) - 1];
        await session.OpenSenderAsync(ct);
        await db.Outbox.Where(row => row.Id == message.Id).ExecuteUpdateAsync(set => set
            .SetProperty(row => row.NextAttemptAt, next).SetProperty(row => row.LastError, reason), ct);
        await session.CommitAsync(ct);
    }

    /// <summary>What was sent is kept a month, to answer a customer who saw nothing arrive.</summary>
    public async Task ForgetOldAsync(CancellationToken ct)
    {
        var limit = clock.GetUtcNow().AddDays(-30);
        await session.OpenSenderAsync(ct);
        await db.Outbox.Where(row => row.CreatedAt < limit).ExecuteDeleteAsync(ct);
        await session.CommitAsync(ct);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Message {Id} ({Kind}) refused: {Reason}")]
    private partial void Refused(Guid id, OutgoingKind kind, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Message {Id} ({Kind}) did not leave at try {Attempt}")]
    private partial void Delayed(Exception error, Guid id, OutgoingKind kind, int attempt);
}
