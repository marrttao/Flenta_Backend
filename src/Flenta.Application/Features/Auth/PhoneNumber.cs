using System.Text.RegularExpressions;
using Flenta.Domain.Exceptions;

namespace Flenta.Application.Features.Auth;

public static partial class PhoneNumber
{
    [GeneratedRegex(@"\A\+[1-9][0-9]{7,14}\z")]
    private static partial Regex International();

    public static string? Normalize(string? value, bool provider = false)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 32) return null;
        var number = value.Trim().Replace(" ", "").Replace("-", "").Replace("(", "").Replace(")", "");
        if (provider && !number.StartsWith('+')) number = "+" + number;
        return International().IsMatch(number) ? number : null;
    }

    public static string Require(string? value) => Normalize(value)
        ?? throw new DomainValidationException("auth.invalid_phone", "Enter an international number beginning with +.");
}
