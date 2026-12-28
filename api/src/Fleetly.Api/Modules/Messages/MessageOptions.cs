using Microsoft.Extensions.Options;

namespace Fleetly.Api.Modules.Messages;

/// <summary>Enabled is false only while the demo year is replayed: nobody receives the messages of an invented past.</summary>
internal sealed class MessageOptions
{
    public bool Enabled { get; set; } = true;
}

/// <summary>The public address of the site, for the links of the messages. Never read from a request: a visitor could forge it.</summary>
internal sealed class SiteOptions
{
    public string Url { get; set; } = "";

    public string Address(string path) => Url.TrimEnd('/') + path;
}

internal enum MailSecurity { StartTls, Tls, None }

internal sealed class EmailOptions
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public MailSecurity Security { get; set; } = MailSecurity.StartTls;
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    /// <summary>The address of the sender. It must belong to a domain that the mail service knows.</summary>
    public string From { get; set; } = "";
    /// <summary>Send to addresses that cannot exist (.test, .example). Only for a mailbox that keeps everything on this machine.</summary>
    public bool AllowReserved { get; set; }
}

/// <summary>Meta's WhatsApp Cloud API. Without a number and a token, nothing is sent there and the rest works the same.</summary>
internal sealed class WhatsAppOptions
{
    public string PhoneNumberId { get; set; } = "";
    public string AccessToken { get; set; } = "";
    public string ApiVersion { get; set; } = "v27.0";

    public bool IsConfigured => PhoneNumberId.Length > 0 && AccessToken.Length > 0;
}

/// <summary>Better to refuse to start than to let people wait for a code that never comes.</summary>
internal sealed class MessageSettingsCheck(IOptions<MessageOptions> messages, IOptions<SiteOptions> site, IOptions<EmailOptions> email) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (messages.Value.Enabled)
        {
            if (!Uri.TryCreate(site.Value.Url, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
            {
                throw new InvalidOperationException("The public address of the site is missing: set Site__Url, for example https://rent.example.com.");
            }

            if (email.Value.Host.Length == 0 || !email.Value.From.Contains('@', StringComparison.Ordinal))
            {
                throw new InvalidOperationException("No mail service: set Email__Host and Email__From. Accounts cannot be confirmed without it.");
            }
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
