using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Fleetly.Api.Tests;

public sealed class HealthTests
{
    // Nothing listens on port 1: the connection is refused at once, like a stopped database.
    private const string StoppedDatabase = "Host=127.0.0.1;Port=1;Database=none;Username=none;Timeout=2";

    private static WebApplicationFactory<Program> CreateApi(string connectionString, string mailHost = "nowhere") =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("ConnectionStrings:Fleetly", connectionString);
            host.UseSetting("Site:Url", "https://rent.example.org");
            host.UseSetting("Email:Host", mailHost);
            host.UseSetting("Email:From", "no-reply@rent.example.org");
        });

    [Fact]
    public async Task Live_answers_even_when_the_database_is_stopped()
    {
        await using var api = CreateApi(StoppedDatabase);

        using var response = await api.CreateClient()
            .GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Ready_is_unavailable_when_the_database_cannot_be_reached()
    {
        await using var api = CreateApi(StoppedDatabase);

        using var response = await api.CreateClient()
            .GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", body); // no address, no user name, no stack trace
    }

    [Fact]
    public async Task Startup_stops_with_a_clear_message_when_the_connection_string_is_missing()
    {
        await using var api = CreateApi("");

        var error = Assert.Throws<InvalidOperationException>(() => api.CreateClient());

        Assert.Contains("ConnectionStrings__Fleetly", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Startup_stops_with_a_clear_message_when_no_mail_service_is_set()
    {
        await using var api = CreateApi(StoppedDatabase, mailHost: "");

        var error = Assert.Throws<InvalidOperationException>(() => api.CreateClient());

        Assert.Contains("Email__Host", error.Message, StringComparison.Ordinal);
    }
}
