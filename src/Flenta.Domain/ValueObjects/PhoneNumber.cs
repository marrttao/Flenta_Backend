using System.Text.RegularExpressions;
using Flenta.Domain.Exceptions;

namespace Flenta.Domain.ValueObjects;

public sealed partial record PhoneNumber
{
    private PhoneNumber(string value) => Value = value;
    public string Value { get; }

    public static PhoneNumber Create(string? value)
    {
        var candidate = Normalize(value);
        if (string.IsNullOrEmpty(candidate) || !Pattern().IsMatch(candidate))
            throw new DomainValidationException("phone.invalid", "A valid phone number is required.");
        return new PhoneNumber(candidate);
    }

    private static string Normalize(string? value) =>
        (value ?? string.Empty).Trim()
            .Replace(" ", "").Replace("-", "")
            .Replace("(", "").Replace(")", "").Replace(".", "");

    public override string ToString() => Value;

    [GeneratedRegex(@"\A\+?\d{10,15}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}