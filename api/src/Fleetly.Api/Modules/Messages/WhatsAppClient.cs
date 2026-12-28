using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Fleetly.Domain;
using Microsoft.Extensions.Options;

namespace Fleetly.Api.Modules.Messages;

/// <summary>
/// Meta's WhatsApp Cloud API. A business may only start a conversation with a template that Meta approved: ours are
/// written in deploy/whatsapp/templates.json, from the same words as the e-mails.
/// </summary>
internal sealed partial class WhatsAppClient(IHttpClientFactory clients, IOptions<WhatsAppOptions> options)
{
    public const string ClientName = "whatsapp";

    /// <summary>Codes of Meta that pass by themselves: too many messages at once, or a service that is busy.</summary>
    private static readonly int[] Passing = [4, 80007, 130429, 131000, 131016, 131048, 131056, 133004];

    public static string TemplateName(CustomerMessageKind kind) =>
        "fleetly_" + CapitalLetter().Replace(kind.ToString(), match => (match.Index == 0 ? "" : "_") + match.Value.ToLowerInvariant());

    /// <summary>Digits only, with the country. Null when no telephone can have this number: it is not worth asking.</summary>
    public static string? Number(string phone)
    {
        var digits = string.Concat(phone.Where(char.IsAsciiDigit));
        if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }
        else if (digits.Length == 8 && !phone.TrimStart().StartsWith('+'))
        {
            digits = "216" + digits; // written the way it is said in Tunisia
        }

        return digits.StartsWith("216", StringComparison.Ordinal)
            ? digits.Length == 11 && digits[3] is >= '2' and <= '9' ? digits : null
            : digits.Length is >= 9 and <= 15 ? digits : null;
    }

    public async Task<string> SendAsync(
        string number, CustomerMessageKind kind, string locale, IReadOnlyDictionary<string, string> values, string? link, CancellationToken ct)
    {
        var settings = options.Value;
        var components = new List<object>
        {
            new
            {
                type = "body",
                parameters = Phrases.Words(Phrases.All[kind].Body(locale))
                    .Select(word => new { type = "text", parameter_name = word, text = OneLine(values[word]) }).ToArray(),
            },
        };
        if (link is not null)
        {
            components.Add(new { type = "button", sub_type = "url", index = "0", parameters = new[] { new { type = "text", text = link.TrimStart('/') } } });
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{settings.ApiVersion}/{settings.PhoneNumberId}/messages")
        {
            Content = JsonContent.Create(new
            {
                messaging_product = "whatsapp",
                recipient_type = "individual",
                to = number,
                type = "template",
                template = new { name = TemplateName(kind), language = new { code = locale }, components },
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.AccessToken);
        try
        {
            using var response = await clients.CreateClient(ClientName).SendAsync(request, ct);
            var answer = await ReadAsync(response, ct);
            if (response.IsSuccessStatusCode && answer?.Messages is [{ Id: { Length: > 0 } id }, ..])
            {
                return id;
            }

            var code = answer?.Error?.Code ?? 0;
            var reason = $"WhatsApp answered {(int)response.StatusCode}, code {code}.";
            throw response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500 || answer?.Error?.IsTransient == true || Passing.Contains(code)
                ? new DelayedMessageException(reason)
                : new RefusedMessageException(reason);
        }
        catch (Exception error) when (error is HttpRequestException || (error is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new DelayedMessageException("WhatsApp cannot be reached.", error);
        }
    }

    private static async Task<Answer?> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<Answer>(ct);
        }
        catch (JsonException)
        {
            return null; // a proxy that answers in HTML
        }
    }

    /// <summary>Meta refuses line breaks and long spaces inside a value.</summary>
    private static string OneLine(string value) => Blank().Replace(value, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Blank();

    [GeneratedRegex("[A-Z]")]
    private static partial Regex CapitalLetter();

    private sealed record Answer(IReadOnlyList<Accepted>? Messages, Refusal? Error);

    private sealed record Accepted(string Id);

    private sealed record Refusal(int Code, [property: JsonPropertyName("is_transient")] bool? IsTransient);
}
