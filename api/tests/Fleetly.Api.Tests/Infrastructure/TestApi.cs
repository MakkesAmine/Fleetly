using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Fleetly.Api.Modules.Accounts;
using Fleetly.Api.Modules.Messages;
using Fleetly.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Fleetly.Api.Tests.Infrastructure;

/// <summary>A clock that the tests can move forward.</summary>
public sealed class MovableClock : TimeProvider
{
    private TimeSpan _ahead;

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + _ahead;

    public void Advance(TimeSpan time) => _ahead += time;
}

/// <summary>The real API, on the test database.</summary>
public sealed class TestApi(TestDatabase database, bool whatsApp = false, bool realAddresses = false) : WebApplicationFactory<Program>
{
    public static readonly string Password = Guid.NewGuid().ToString("N");

    public MovableClock Clock { get; } = new();
    public ErrorLog Errors { get; } = new();
    internal RecordingMail Mail { get; } = new();
    public RecordingMeta Meta { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Fleetly", database.AppConnection);
        builder.UseSetting("Site:Url", "https://rent.example.org");
        builder.UseSetting("Email:Host", "nowhere");
        builder.UseSetting("Email:From", "no-reply@rent.example.org");
        builder.UseSetting("Email:AllowReserved", realAddresses ? "false" : "true");
        if (whatsApp)
        {
            builder.UseSetting("WhatsApp:PhoneNumberId", "1000");
            builder.UseSetting("WhatsApp:AccessToken", "test-token");
        }

        builder.UseSetting("RateLimits:Global", "1000000");
        builder.UseSetting("RateLimits:SignIn", "1000000");
        builder.UseSetting("RateLimits:Search", "1000000");
        builder.UseSetting("RateLimits:Booking", "1000000");
        builder.UseSetting("Schedule:Enabled", "false");
        builder.ConfigureLogging(logging => logging.ClearProviders().AddProvider(Errors));
        builder.ConfigureServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Clock));
            services.Replace(ServiceDescriptor.Singleton<IMailTransport>(Mail));
            services.AddHttpClient(WhatsAppClient.ClientName).ConfigurePrimaryHttpMessageHandler(() => Meta);
        });
    }

    public async Task<ApiClient> VisitorAsync()
    {
        var client = new ApiClient(CreateClient(), Errors);
        await client.RefreshTokenAsync();
        return client;
    }

    /// <summary>What the scheduled task does every few seconds.</summary>
    public async Task<int> SendMessagesAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MessageSender>().SendDueAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>An account whose address is already proven, unless the test is about that.</summary>
    public async Task<ApiClient> RegisterAsync(string email, string name = "Test Person", bool confirmed = true)
    {
        var client = await VisitorAsync();
        client.Session = await client.PostAsync<SessionDto>("/api/accounts", new RegisterRequest(email, Password, name, "fr"));
        if (confirmed)
        {
            await database.OwnerAsync("UPDATE fleetly.app_user SET email_confirmed_at = now() WHERE id = $1", client.Session.Account!.Id);
        }

        await client.RefreshTokenAsync();
        return client;
    }

    public async Task<ApiClient> StaffAsync(SampleAgency agency, MemberRole role = MemberRole.Employee, string? email = null)
    {
        email ??= $"{role}-{agency.Slug}@example.test".ToLowerInvariant();
        var client = await RegisterAsync(email, $"{role} {agency.Slug}");
        await database.OwnerAsync("""
            INSERT INTO fleetly.agency_member (agency_id, user_id, role, display_name, email) VALUES ($1, $2, $3, $4, $4)
            """, agency.Id, client.Session!.Account!.Id, role.ToString(), email);
        return client;
    }
}

/// <summary>A browser tab: keeps its cookies and sends the antiforgery token.</summary>
public sealed class ApiClient(HttpClient http, ErrorLog errors)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly Dictionary<string, string> _cookies = [];

    public HttpClient Http { get; } = http;
    public SessionDto? Session { get; set; }

    /// <summary>For the live connection, which does not go through the HTTP client.</summary>
    public string CookieHeader => string.Join("; ", _cookies.Select(cookie => $"{cookie.Key}={cookie.Value}"));

    public async Task RefreshTokenAsync()
    {
        using var response = await Http.GetAsync(new Uri("/api/session", UriKind.Relative));
        var cookie = response.Headers.GetValues("Set-Cookie").First(value => value.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal));
        Http.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");
        Http.DefaultRequestHeaders.Add("X-XSRF-TOKEN", Uri.UnescapeDataString(cookie["XSRF-TOKEN=".Length..cookie.IndexOf(';', StringComparison.Ordinal)]));
    }

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body = null, Guid? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body, options: Json) };
        if (idempotencyKey is { } key)
        {
            request.Headers.Add("Idempotency-Key", key.ToString());
        }

        var response = await Http.SendAsync(request);
        foreach (var cookie in response.Headers.TryGetValues("Set-Cookie", out var values) ? values : [])
        {
            var pair = cookie.Split(';')[0].Split('=', 2);
            _cookies[pair[0]] = pair[1];
        }

        return response;
    }

    public Task<T> GetAsync<T>(string url) => ReadAsync<T>(SendAsync(HttpMethod.Get, url));

    public Task<T> PostAsync<T>(string url, object? body = null, Guid? idempotencyKey = null) =>
        ReadAsync<T>(SendAsync(HttpMethod.Post, url, body, idempotencyKey));

    public Task<T> PutAsync<T>(string url, object? body = null) => ReadAsync<T>(SendAsync(HttpMethod.Put, url, body));

    public async Task<(int Status, string Code)> RefusalAsync(HttpMethod method, string url, object? body = null, Guid? idempotencyKey = null)
    {
        using var response = await SendAsync(method, url, body, idempotencyKey);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode >= 400, $"{method} {url} was accepted: {text}");
        return ((int)response.StatusCode, Code(text));
    }

    public static string Code(string text)
    {
        if (text.Length == 0)
        {
            return "";
        }

        using var problem = JsonDocument.Parse(text);
        return problem.RootElement.TryGetProperty("code", out var code) ? code.GetString()! : "";
    }

    private async Task<T> ReadAsync<T>(Task<HttpResponseMessage> sending)
    {
        using var response = await sending;
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.RequestMessage?.RequestUri}: {(int)response.StatusCode} {text} {((int)response.StatusCode >= 500 ? errors : null)}");
        return typeof(T) == typeof(string) ? (T)(object)text : JsonSerializer.Deserialize<T>(text, Json)!;
    }
}

public abstract class ApiTest(DatabaseServer server) : DatabaseTest(server)
{
    protected TestApi Api { get; private set; } = null!;
    protected SampleAgency Jasmin { get; private set; } = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Jasmin = await SampleAgency.CreateAsync(Database, "jasmin");
        Api = new TestApi(Database);
    }

    public override async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        await Api.DisposeAsync();
        await base.DisposeAsync();
    }

    /// <summary>A local time of the agency (UTC+1), some days from today.</summary>
    protected DateTimeOffset At(int days, int hour, int minute = 0) =>
        new(Api.Clock.GetUtcNow().ToOffset(TimeSpan.FromHours(1)).Date.AddDays(days).AddHours(hour).AddMinutes(minute), TimeSpan.FromHours(1));
}
