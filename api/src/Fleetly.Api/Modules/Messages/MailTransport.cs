using System.Net.Sockets;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Fleetly.Api.Modules.Messages;

/// <summary>Refused for good: trying again would not help.</summary>
internal sealed class RefusedMessageException(string reason, Exception? cause = null) : Exception(reason, cause);

/// <summary>Could not leave this time: worth another try.</summary>
internal sealed class DelayedMessageException(string reason, Exception? cause = null) : Exception(reason, cause);

internal interface IMailTransport
{
    /// <summary>Returns the identifier given to the message.</summary>
    Task<string> SendAsync(Letter letter, CancellationToken ct);
}

internal sealed class SmtpTransport(IOptions<EmailOptions> options) : IMailTransport
{
    public async Task<string> SendAsync(Letter letter, CancellationToken ct)
    {
        var settings = options.Value;
        using var message = new MimeMessage();
        try
        {
            // The mail service only accepts its own domain as sender. The answer goes to the agency.
            message.From.Add(new MailboxAddress(letter.SenderName, settings.From));
            message.To.Add(new MailboxAddress("", letter.Recipient));
            if (letter.ReplyTo is { Length: > 0 } answer)
            {
                message.ReplyTo.Add(new MailboxAddress(letter.SenderName, answer));
            }
        }
        catch (ParseException error)
        {
            throw new RefusedMessageException("The address cannot be read.", error);
        }

        message.Subject = letter.Subject;
        message.Headers.Add("Auto-Submitted", "auto-generated"); // no answering machine answers us
        message.Body = new BodyBuilder { TextBody = letter.Text(), HtmlBody = letter.Html() }.ToMessageBody();

        using var client = new SmtpClient { Timeout = 15_000 };
        try
        {
            await client.ConnectAsync(settings.Host, settings.Port, settings.Security switch
            {
                MailSecurity.Tls => SecureSocketOptions.SslOnConnect,
                MailSecurity.StartTls => SecureSocketOptions.StartTls,
                _ => SecureSocketOptions.None,
            }, ct);
            if (settings.User.Length > 0)
            {
                await client.AuthenticateAsync(settings.User, settings.Password, ct);
            }

            await client.SendAsync(message, ct);
            await client.DisconnectAsync(quit: true, CancellationToken.None);
        }
        catch (SmtpCommandException error) when (error.ErrorCode == SmtpErrorCode.RecipientNotAccepted && (int)error.StatusCode >= 500)
        {
            throw new RefusedMessageException($"The mailbox refused it ({(int)error.StatusCode}).", error);
        }
        catch (Exception error) when (error is SmtpCommandException or SmtpProtocolException or AuthenticationException or SslHandshakeException
            or ServiceNotConnectedException or IOException or SocketException or TimeoutException)
        {
            throw new DelayedMessageException($"The mail service did not take it ({error.GetType().Name}).", error);
        }

        return message.MessageId ?? "";
    }
}
