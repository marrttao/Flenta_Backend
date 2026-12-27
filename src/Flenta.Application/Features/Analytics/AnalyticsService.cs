using Flenta.Application.Abstractions;
using Flenta.Application.Abstractions.Banking;
using Flenta.Domain.Exceptions;
using Flenta.Domain.ValueObjects;

namespace Flenta.Application.Features.Analytics;

public sealed record CategoryTotal(string Name, decimal Amount, decimal Percent);
public sealed record AnalyticsBucket(decimal Total, IReadOnlyList<CategoryTotal> Categories, decimal PreviousTotal, decimal ChangePercent);

/// <summary>Spending and Income describe one currency by category; Currencies holds the totals of every currency.</summary>
public sealed record AnalyticsSummary(
    string Currency,
    DateOnly From,
    DateOnly Through,
    DateOnly PreviousFrom,
    DateOnly PreviousThrough,
    AnalyticsBucket Spending,
    AnalyticsBucket Income,
    IReadOnlyList<CurrencyAnalytics> Currencies);

public sealed class AnalyticsService(IBankingRepository repository, IFinanceRepository finance, ICurrentUser user, IClock clock)
{
    private const int MaximumDays = 367;

    public async Task<AnalyticsSummary> SummaryAsync(DateOnly? from, DateOnly? through, string? currency, CancellationToken ct)
    {
        var owner = user.Profile.Id;
        var end = through ?? DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        if (end == DateOnly.MaxValue || end.Year < 2000) throw InvalidRange();
        var start = from ?? await DefaultStartAsync(owner, end, ct);
        if (start.Year < 2000 || end < start || end.DayNumber - start.DayNumber >= MaximumDays) throw InvalidRange();

        var target = string.IsNullOrWhiteSpace(currency)
            ? (await repository.AccountsAsync(owner, ct)).FirstOrDefault()?.CurrencyCode ?? "UAH"
            : Currency.Parse(currency);

        // Up to a month is compared with the same dates a month earlier, longer periods with the days right before them.
        var days = end.DayNumber - start.DayNumber + 1;
        var withinMonth = (start.Year == 9999 && start.Month == 12) || start.AddMonths(1) > end;
        var (previousStart, previousEnd) = withinMonth
            ? (start.AddMonths(-1), end.AddMonths(-1))
            : (start.AddDays(-days), start.AddDays(-1));

        var current = await finance.CategoriesAsync(owner, target, Midnight(start), Midnight(end.AddDays(1)), ct);
        var previous = await finance.CategoriesAsync(owner, target, Midnight(previousStart), Midnight(previousEnd.AddDays(1)), ct);
        var currencies = await finance.AnalyticsAsync(owner, Midnight(start), Midnight(end.AddDays(1)), ct);

        return new AnalyticsSummary(target, start, end, previousStart, previousEnd,
            Bucket(current.Spending, previous.Spending), Bucket(current.Income, previous.Income), currencies);
    }

    private async Task<DateOnly> DefaultStartAsync(Guid owner, DateOnly end, CancellationToken ct)
    {
        var limit = end.AddDays(1 - MaximumDays);
        var earliest = await repository.EarliestTransactionAsync(owner, ct);
        var first = earliest is null ? end : DateOnly.FromDateTime(earliest.Value.UtcDateTime);
        return first > end ? end : first < limit ? limit : first;
    }

    private static AnalyticsBucket Bucket(IReadOnlyDictionary<string, decimal> current, IReadOnlyDictionary<string, decimal> previous)
    {
        var total = current.Values.Sum();
        var before = previous.Values.Sum();
        var categories = current.OrderByDescending(c => c.Value).ThenBy(c => c.Key, StringComparer.Ordinal)
            .Select(c => new CategoryTotal(c.Key, c.Value, total == 0 ? 0 : Math.Round(c.Value / total * 100m, 0, MidpointRounding.AwayFromZero))).ToArray();
        var change = before == 0 ? 0 : Math.Round((total - before) / before * 100m, 1, MidpointRounding.AwayFromZero);
        return new AnalyticsBucket(total, categories, before, change);
    }

    private static DateTimeOffset Midnight(DateOnly date) => new(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

    private static DomainValidationException InvalidRange() => new("analytics.invalid_range", "Choose up to 367 calendar days.");
}
