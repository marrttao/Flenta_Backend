using Flenta.Domain.Entities;
using Flenta.Application.Abstractions;
using Flenta.Application.Abstractions.Banking;
using Flenta.Domain.Exceptions;

namespace Flenta.Application.Features.Analytics;

public sealed record CategoryTotal(string Name, decimal Amount, decimal Percent);
public sealed record AnalyticsBucket(decimal Total, IReadOnlyList<CategoryTotal> Categories, decimal PreviousTotal, decimal ChangePercent);
public sealed record AnalyticsSummary(
    string Currency,
    DateOnly From,
    DateOnly Through,
    DateOnly PreviousFrom,
    DateOnly PreviousThrough,
    AnalyticsBucket Spending,
    AnalyticsBucket Income);

public sealed class AnalyticsService(IBankingRepository repository, ICurrentUser user)
{
    public async Task<AnalyticsSummary> SummaryAsync(DateOnly? from, DateOnly? through, string? currency, CancellationToken ct)
    {
        var accounts = await repository.AccountsAsync(user.Profile.Id, ct);
        var targetCurrency = currency ?? accounts.FirstOrDefault()?.CurrencyCode ?? "UAH";

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        DateOnly startDate;
        DateOnly endDate;

        if (from is null || through is null)
        {
            var earliest = await repository.EarliestTransactionAsync(user.Profile.Id, ct);
            startDate = earliest is null ? today : DateOnly.FromDateTime(earliest.Value.UtcDateTime);
            endDate = today;
        }
        else
        {
            startDate = from.Value;
            endDate = through.Value;
        }

        if (endDate < startDate || endDate.DayNumber - startDate.DayNumber > 366)
            throw new DomainValidationException("analytics.invalid_range", "Choose up to 367 calendar days.");

        var previousFrom = startDate.AddMonths(-1);
        var previousThrough = endDate.AddMonths(-1);

        var start = new DateTimeOffset(startDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var end = new DateTimeOffset(endDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)).AddDays(1);

        var own = accounts.ToDictionary(a => a.Id, a => a.CurrencyCode);
        var current = await repository.TransactionsAsync(user.Profile.Id, 0, 200, ct, TransactionFilter.Create(null, startDate, endDate, null, null));
        var previous = await repository.TransactionsAsync(user.Profile.Id, 0, 200, ct, TransactionFilter.Create(null, previousFrom, previousThrough, null, null));

        var filtered = current.Where(t => t.Status == TransactionStatus.Completed && t.CurrencyCode == targetCurrency).ToArray();
        var previousFiltered = previous.Where(t => t.Status == TransactionStatus.Completed && t.CurrencyCode == targetCurrency).ToArray();

        decimal spending = 0, income = 0, prevSpending = 0, prevIncome = 0;
        var spendingByCategory = new Dictionary<string, decimal>();
        var incomeByCategory = new Dictionary<string, decimal>();

        foreach (var t in filtered)
        {
            var outgoing = t.SourceAccountId != Guid.Empty && own.ContainsKey(t.SourceAccountId) && (t.DestinationAccountId is null || !own.ContainsKey(t.DestinationAccountId.Value));
            var incoming = t.DestinationAccountId is { } dest && own.ContainsKey(dest) && !own.ContainsKey(t.SourceAccountId);
            var amount = t.AmountMinorUnits / 100m;
            if (outgoing)
            {
                spending += amount;
                var key = t.Category ?? "Other";
                spendingByCategory[key] = spendingByCategory.GetValueOrDefault(key) + amount;
            }
            else if (incoming)
            {
                income += amount;
                var key = t.Category ?? "Other";
                incomeByCategory[key] = incomeByCategory.GetValueOrDefault(key) + amount;
            }
        }

        foreach (var t in previousFiltered)
        {
            var outgoing = t.SourceAccountId != Guid.Empty && own.ContainsKey(t.SourceAccountId) && (t.DestinationAccountId is null || !own.ContainsKey(t.DestinationAccountId.Value));
            var incoming = t.DestinationAccountId is { } dest && own.ContainsKey(dest) && !own.ContainsKey(t.SourceAccountId);
            var amount = t.AmountMinorUnits / 100m;
            if (outgoing) prevSpending += amount;
            else if (incoming) prevIncome += amount;
        }

        static decimal Change(decimal now, decimal before) => before == 0 ? 0 : Math.Round((now - before) / before * 100m, 1, MidpointRounding.AwayFromZero);
        static IReadOnlyList<CategoryTotal> Totals(Dictionary<string, decimal> map, decimal total) =>
            total == 0 ? [] : map.OrderByDescending(kv => kv.Value).Select(kv => new CategoryTotal(kv.Key, kv.Value, Math.Round(kv.Value / total * 100m, 0, MidpointRounding.AwayFromZero))).ToArray();

        return new AnalyticsSummary(
            targetCurrency,
            startDate,
            endDate,
            previousFrom,
            previousThrough,
            new AnalyticsBucket(spending, Totals(spendingByCategory, spending), prevSpending, Change(spending, prevSpending)),
            new AnalyticsBucket(income, Totals(incomeByCategory, income), prevIncome, Change(income, prevIncome)));
    }
}