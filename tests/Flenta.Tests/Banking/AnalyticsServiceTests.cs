using System.Reflection;
using Flenta.Application.Abstractions;
using Flenta.Application.Abstractions.Banking;
using Flenta.Application.Features.Analytics;
using Flenta.Domain.Entities;
using Flenta.Domain.Exceptions;
using Flenta.Domain.ValueObjects;

namespace Flenta.Tests.Banking;

public sealed class AnalyticsServiceTests
{
    [Theory]
    [InlineData("9999-12-01", "9999-12-30", "9999-11-01", "9999-11-30")]
    [InlineData("2026-03-01", "2026-03-31", "2026-02-01", "2026-02-28")]
    public async Task Calendar_comparison_handles_the_supported_date_range(string from, string through, string previousFrom, string previousThrough)
    {
        var result = await Service().SummaryAsync(DateOnly.Parse(from), DateOnly.Parse(through), "UAH", default);
        Assert.Equal(DateOnly.Parse(previousFrom), result.PreviousFrom);
        Assert.Equal(DateOnly.Parse(previousThrough), result.PreviousThrough);
        Assert.Equal(0m, result.Spending.Total);
    }

    [Fact]
    public async Task Zero_value_categories_do_not_cause_division_by_zero()
    {
        var finance = DispatchProxy.Create<IFinanceRepository, RepositoryProbe>();
        ((RepositoryProbe)(object)finance).Amounts = new(new Dictionary<string, decimal> { ["Purchase"] = 0m }, new Dictionary<string, decimal>());
        var result = await Service(finance).SummaryAsync(new(2026, 12, 1), new(2026, 12, 2), "UAH", default);
        Assert.Equal(0m, Assert.Single(result.Spending.Categories).Percent);
        Assert.Equal(0m, result.Spending.Total);
    }

    [Fact]
    public async Task An_unrepresentable_exclusive_end_is_still_rejected_as_validation()
    {
        var error = await Assert.ThrowsAsync<DomainValidationException>(() => Service().SummaryAsync(new(9999, 12, 1), DateOnly.MaxValue, "UAH", default));
        Assert.Equal("analytics.invalid_range", error.Code);
    }

    private static AnalyticsService Service(IFinanceRepository? finance = null) => new(
        DispatchProxy.Create<IBankingRepository, RepositoryProbe>(),
        finance ?? DispatchProxy.Create<IFinanceRepository, RepositoryProbe>(), new User(), new Clock());

    public class RepositoryProbe : DispatchProxy
    {
        public CategoryAmounts Amounts { get; set; } = new(new Dictionary<string, decimal>(), new Dictionary<string, decimal>());
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
        {
            nameof(IFinanceRepository.CategoriesAsync) => Task.FromResult(Amounts),
            nameof(IFinanceRepository.AnalyticsAsync) => Task.FromResult<IReadOnlyList<CurrencyAnalytics>>([]),
            _ => throw new InvalidOperationException("An explicit period and currency must not require other repository calls.")
        };
    }
    private sealed class User : ICurrentUser
    {
        public UserProfile Profile { get; } = new(Guid.NewGuid(), EmailAddress.Create("analytics@example.test"), "Test", true);
        public string AccessToken => "fixture";
    }
    private sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow => new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
    }
}
