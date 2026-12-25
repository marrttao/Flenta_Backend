using Flenta.Domain.Entities;
using Flenta.Domain.Exceptions;

namespace Flenta.Application.Abstractions.Banking;

public sealed record TransactionFilter(string Query, DateTimeOffset? From, DateTimeOffset? Until,
    TransactionKind? Kind, TransactionStatus? Status, string? Category = null,
    string? Direction = null, Guid? CardId = null)
{
    public static TransactionFilter Create(string? query, DateOnly? from, DateOnly? through, string? kind, string? status,
        string? category = null, string? direction = null, Guid? cardId = null)
    {
        var text = query?.Trim() ?? "";
        if (text.Length > 100 || text.Any(char.IsControl) || through == DateOnly.MaxValue || from > through)
            throw Invalid();
        var normalizedCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
        if (normalizedCategory is { Length: > 32 } || normalizedCategory?.Any(char.IsControl) == true)
            throw Invalid();
        var normalizedDirection = string.IsNullOrWhiteSpace(direction) ? null : direction.Trim().ToLowerInvariant();
        if (normalizedDirection is not (null or "incoming" or "outgoing"))
            throw Invalid();
        return new(text, from?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            through?.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            Parse<TransactionKind>(kind), Parse<TransactionStatus>(status),
            normalizedCategory, normalizedDirection, cardId);
    }

    private static T? Parse<T>(string? value) where T : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return Enum.TryParse<T>(value, true, out var parsed) && Enum.IsDefined(parsed) && parsed.ToString().Equals(value, StringComparison.OrdinalIgnoreCase)
            ? parsed : throw Invalid();
    }

    private static DomainValidationException Invalid() => new("transactions.invalid_filter", "Check the search text, period, type and status.");
}