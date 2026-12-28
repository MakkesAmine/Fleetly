using System.Security.Claims;
using System.Threading.RateLimiting;

namespace Fleetly.Api.Platform;

/// <summary>Requests per minute. Signed-in people are counted by account, others by address.</summary>
internal sealed class RateLimitOptions
{
    public int Global { get; set; } = 900;
    public int SignIn { get; set; } = 10;
    public int Search { get; set; } = 180;
    public int Booking { get; set; } = 20;
}

internal static class RateLimits
{
    public const string SignIn = "sign-in";
    public const string Search = "search";
    public const string Booking = "booking";

    public static void AddFleetlyRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        var limits = configuration.GetSection("RateLimits").Get<RateLimitOptions>() ?? new();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = "30";
                await context.HttpContext.Response.WriteAsJsonAsync(
                    new { status = 429, title = "Too many requests.", code = "TOO_MANY_REQUESTS" },
                    options: null, contentType: "application/problem+json", cancellationToken);
            };
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                // The probes of Docker and of the host are not visitors.
                http.Request.Path.StartsWithSegments("/health")
                    ? RateLimitPartition.GetNoLimiter("health")
                    : PerMinute($"global:{Who(http)}", limits.Global));
            options.AddPolicy(SignIn, http => PerMinute($"sign-in:{Address(http)}", limits.SignIn));
            options.AddPolicy(Search, http => PerMinute($"search:{Who(http)}", limits.Search));
            options.AddPolicy(Booking, http => PerMinute($"booking:{Who(http)}", limits.Booking));
        });
    }

    private static RateLimitPartition<string> PerMinute(string key, int permits) =>
        RateLimitPartition.GetSlidingWindowLimiter(key, _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 6,
            QueueLimit = 0,
        });

    private static string Who(HttpContext http) =>
        http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? Address(http);

    private static string Address(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
