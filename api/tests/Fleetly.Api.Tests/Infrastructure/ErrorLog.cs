using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Fleetly.Api.Tests.Infrastructure;

/// <summary>Keeps the unexpected errors of the server, to show them when a test fails.</summary>
public sealed class ErrorLog : ILoggerProvider, ILogger
{
    private readonly ConcurrentQueue<string> _errors = new();

    public override string ToString() => string.Join(Environment.NewLine, _errors);

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel))
        {
            _errors.Enqueue(formatter(state, exception) + Environment.NewLine + exception);
        }
    }

    public void Dispose()
    {
    }
}
