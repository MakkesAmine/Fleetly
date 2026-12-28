using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Fleetly.Api.Modules.Messages;

namespace Fleetly.Api.Tests.Infrastructure;

/// <summary>A mail service that keeps everything, and fails when the test asks for it.</summary>
internal sealed class RecordingMail : IMailTransport
{
    private readonly ConcurrentQueue<Letter> _sent = [];

    public Exception? Failure { get; set; }

    public IReadOnlyList<Letter> Sent => [.. _sent];

    public Letter Last(string recipient) => _sent.Last(letter => letter.Recipient == recipient);

    public async Task<string> SendAsync(Letter letter, CancellationToken ct)
    {
        await Task.Delay(5, ct);
        if (Failure is not null)
        {
            throw Failure;
        }

        _sent.Enqueue(letter);
        return Guid.NewGuid().ToString();
    }
}

/// <summary>Stands in for Meta: keeps the requests and gives the answer chosen by the test.</summary>
public sealed class RecordingMeta : HttpMessageHandler
{
    public List<(string Address, string? Token, string Body)> Requests { get; } = [];
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
    public string Answer { get; set; } = """{"messaging_product":"whatsapp","messages":[{"id":"wamid.1","message_status":"accepted"}]}""";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add((request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), await request.Content!.ReadAsStringAsync(cancellationToken)));
        return new HttpResponseMessage(Status) { Content = new StringContent(Answer, Encoding.UTF8, "application/json") };
    }
}
