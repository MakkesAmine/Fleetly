using System.Diagnostics;
using Fleetly.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fleetly.Api.Platform;

/// <summary>An expected refusal with its HTTP status. The interface translates the code.</summary>
internal sealed class ApiException(int status, string code, string message, IReadOnlyDictionary<string, object?>? details = null)
    : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public IReadOnlyDictionary<string, object?> Details { get; } = details ?? new Dictionary<string, object?>();

    // Also used for a row of another agency: its existence is not revealed.
    public static ApiException NotFound(string what = "resource") =>
        new(StatusCodes.Status404NotFound, "NOT_FOUND", $"This {what} does not exist.");

    public static ApiException Conflict(string code, string message, IReadOnlyDictionary<string, object?>? details = null) =>
        new(StatusCodes.Status409Conflict, code, message, details);

    public static ApiException Invalid(string code, string message, IReadOnlyDictionary<string, object?>? details = null) =>
        new(StatusCodes.Status422UnprocessableEntity, code, message, details);
}

/// <summary>
/// One place decides what leaves the server when something fails: a stable code, never a stack trace nor SQL.
/// </summary>
internal sealed partial class ProblemHandler(IProblemDetailsService problems, ILogger<ProblemHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            return true; // the visitor left
        }

        var (status, code, message, details) = Describe(exception);
        if (status >= 500)
        {
            LogUnexpected(logger, httpContext.Request.Method, httpContext.Request.Path, exception);
        }

        httpContext.Response.StatusCode = status;
        var problem = new ProblemDetails { Status = status, Title = message };
        foreach (var (key, value) in details)
        {
            problem.Extensions[key] = value;
        }

        problem.Extensions["code"] = code; // last: no detail can replace it

        if (status >= 500)
        {
            problem.Extensions["traceId"] = Activity.Current?.TraceId.ToString() ?? httpContext.TraceIdentifier;
        }

        return await problems.TryWriteAsync(new() { HttpContext = httpContext, ProblemDetails = problem, Exception = exception });
    }

    private static (int Status, string Code, string Message, IReadOnlyDictionary<string, object?> Details) Describe(Exception exception)
    {
        IReadOnlyDictionary<string, object?> none = new Dictionary<string, object?>();
        return exception switch
        {
            ApiException refusal => (refusal.Status, refusal.Code, refusal.Message, refusal.Details),
            BusinessRuleException rule => (StatusCodes.Status422UnprocessableEntity, rule.Code, rule.Message, rule.Details),
            BadHttpRequestException bad => (bad.StatusCode, "BAD_REQUEST", "The request cannot be read.", none),
            _ when FindPostgres(exception) is { } database => database.SqlState switch
            {
                // The calendar said no: someone else took the car first.
                PostgresErrorCodes.ExclusionViolation =>
                    (StatusCodes.Status409Conflict, "VEHICLE_TAKEN", "This vehicle has just been booked for these dates.", none),
                PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure =>
                    (StatusCodes.Status409Conflict, "TRY_AGAIN", "Someone else changed the same thing. Try again.", none),
                PostgresErrorCodes.UniqueViolation =>
                    (StatusCodes.Status409Conflict, "ALREADY_EXISTS", "This already exists.", none),
                PostgresErrorCodes.CheckViolation when database.ConstraintName == "vehicle_odometer_forward" =>
                    (StatusCodes.Status422UnprocessableEntity, "ODOMETER_BACKWARDS", "The odometer cannot go back.", none),
                PostgresErrorCodes.CheckViolation =>
                    (StatusCodes.Status422UnprocessableEntity, "INVALID_VALUE", "A value is outside its limits.", none),
                PostgresErrorCodes.RestrictViolation =>
                    (StatusCodes.Status409Conflict, "DOCUMENT_FROZEN", "A signed document cannot change.", none),
                _ => (StatusCodes.Status500InternalServerError, "UNEXPECTED", "Something went wrong.", none),
            },
            _ => (StatusCodes.Status500InternalServerError, "UNEXPECTED", "Something went wrong.", none),
        };
    }

    public static PostgresException? FindPostgres(Exception? exception) => exception switch
    {
        PostgresException found => found,
        DbUpdateException { InnerException: { } inner } => FindPostgres(inner),
        InvalidOperationException { InnerException: { } inner } => FindPostgres(inner),
        _ => null,
    };

    [LoggerMessage(Level = LogLevel.Error, Message = "{Method} {Path} failed")]
    private static partial void LogUnexpected(ILogger logger, string method, string path, Exception exception);
}
