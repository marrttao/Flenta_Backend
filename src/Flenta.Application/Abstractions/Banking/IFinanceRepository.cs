using Flenta.Domain.Entities;

namespace Flenta.Application.Abstractions.Banking;

public interface IFinanceRepository
{
    Task<IReadOnlyList<SavingsGoal>> GoalsAsync(Guid owner, CancellationToken cancellationToken);
    Task<SavingsGoal?> GoalAsync(Guid owner, Guid id, bool forUpdate, CancellationToken cancellationToken);
    Task<SavingsGoal?> AutomaticGoalAsync(Guid owner, Guid fundingAccount, CancellationToken cancellationToken);
    Task<BankAccount?> SavingsAccountAsync(Guid owner, Guid id, CancellationToken cancellationToken);
    Task<ExchangeQuote?> QuoteAsync(Guid owner, Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<BankTransaction>> CashbackAsync(Guid owner, int offset, int limit, CancellationToken cancellationToken);
    Task<IReadOnlyList<CurrencyAnalytics>> AnalyticsAsync(Guid owner, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken);
    Task<CategoryAmounts> CategoriesAsync(Guid owner, string currency, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken);
    void Add(SavingsGoal goal);
    void Add(ExchangeQuote quote);
}

public sealed record CurrencyAnalytics(string Currency, decimal AvailableBalance, decimal SavingsBalance, decimal Income,
    decimal Expenses, decimal Fees, decimal Cashback, decimal SavingsDeposited, decimal SavingsWithdrawn,
    decimal ExchangedOut, decimal ExchangedIn, int Purchases);
public sealed record CategoryAmounts(IReadOnlyDictionary<string, decimal> Spending, IReadOnlyDictionary<string, decimal> Income);

public sealed record CurrencyRates(DateOnly Date, string Source, IReadOnlyDictionary<string, decimal> UahPerUnit);
public interface IExchangeRateProvider
{
    Task<CurrencyRates> GetAsync(CancellationToken cancellationToken);
}
