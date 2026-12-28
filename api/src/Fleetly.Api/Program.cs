using System.Net;
using System.Text.Json.Serialization;
using Fleetly.Api;
using Fleetly.Api.Health;
using Fleetly.Api.Platform;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Fleetly");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "The database connection string is missing: set the ConnectionStrings__Fleetly environment variable.");
}

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = 8 * 1024 * 1024; // photos and signature of a handover
});
builder.Services.AddNpgsqlDataSource(connectionString);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ProblemHandler>();
builder.Services.AddValidation();
builder.Services.AddOpenApi(options => options.AddSchemaTransformer<EnumSchemaNames>());
builder.Services.AddFleetlyRateLimits(builder.Configuration);
builder.Services.AddFleetly(builder.Configuration);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    // Only our own web server may tell who the visitor is: anyone could forge this header otherwise.
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownProxies.Clear();
    options.KnownIPNetworks.Clear();
    foreach (var network in builder.Configuration.GetSection("Proxy:Networks").Get<string[]>() ?? [])
    {
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    }
});
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", tags: [DatabaseHealthCheck.ReadyTag], timeout: TimeSpan.FromSeconds(3));

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.Use((context, next) =>
{
    var headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.CacheControl = "no-store"; // endpoints open to everyone relax it themselves
    headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'self'";
    return next(context);
});
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

// Live: the process answers. Ready: it can also reach its database.
app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains(DatabaseHealthCheck.ReadyTag) });
app.MapFleetlyModules();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi("/api/openapi.json");
}

app.Run();
