namespace Fleetly.Domain;

/// <summary>
/// A rule of the trade says no. The code is stable and the interface translates it; the message is for developers.
/// </summary>
public sealed class BusinessRuleException(string code, string message, IReadOnlyDictionary<string, object?>? details = null)
    : Exception(message)
{
    public string Code { get; } = code;

    public IReadOnlyDictionary<string, object?> Details { get; } = details ?? new Dictionary<string, object?>();
}
