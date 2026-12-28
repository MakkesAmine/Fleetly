namespace Fleetly.Domain.Money;

public static class Advance
{
    /// <summary>Half is rounded up to the next dinar: an amount somebody can read out and pay.</summary>
    public static long Of(PaymentPlan plan, long totalMillimes) => plan == PaymentPlan.Full
        ? totalMillimes
        : Math.Min(totalMillimes, ((totalMillimes + 1) / 2 + 999) / 1000 * 1000);
}

/// <summary>A Tunisian account number: 20 digits, the last two being a key over the others.</summary>
public static class Rib
{
    public static string? Read(string text)
    {
        var digits = string.Concat(text.Where(letter => !char.IsWhiteSpace(letter) && letter is not ('-' or '.')));
        return digits.Length == 20 && digits.All(char.IsAsciiDigit) && Key(digits) == 0 ? digits : null;
    }

    /// <summary>The international form: the check digits of a Tunisian account are always 59.</summary>
    public static string Iban(string rib) => $"TN59{rib}";

    private static int Key(string digits) => digits.Aggregate(0, (rest, digit) => (rest * 10 + (digit - '0')) % 97);
}
