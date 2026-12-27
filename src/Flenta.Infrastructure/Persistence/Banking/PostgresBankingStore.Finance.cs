using System.Data;
using Flenta.Application.Abstractions.Banking;
using Flenta.Domain.Entities;
using Flenta.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Flenta.Infrastructure.Persistence.Banking;

internal sealed partial class PostgresBankingStore
{
    public async Task<IReadOnlyList<BankTransaction>> CashbackAsync(Guid owner, int offset, int limit, CancellationToken ct) =>
        await ReadAsync(() => db.Transactions.AsNoTracking().Where(t => t.InitiatorId == owner && t.Kind == TransactionKind.Purchase
            && t.Status == TransactionStatus.Completed && t.CashbackMinorUnits > 0
            && !db.AdminAudit.Any(a => a.RelatedTransactionId == t.Id && a.Action == "TransactionCompensation"))
            .OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id).Skip(offset).Take(limit).ToListAsync(ct));

    public async Task<IReadOnlyList<SavingsGoal>> GoalsAsync(Guid owner, CancellationToken ct) =>
        await ReadAsync(() => db.Goals.AsNoTracking().Where(g => g.OwnerId == owner).OrderBy(g => g.CreatedAt).ThenBy(g => g.Id).ToListAsync(ct));

    public async Task<SavingsGoal?> GoalAsync(Guid owner, Guid id, bool forUpdate, CancellationToken ct)
    {
        if (!forUpdate) return await ReadAsync(() => db.Goals.AsNoTracking().SingleOrDefaultAsync(g => g.OwnerId == owner && g.Id == id, ct));
        return (await db.Goals.FromSqlInterpolated($"SELECT * FROM banking.goals WHERE \"Id\" = {id} AND \"OwnerId\" = {owner} FOR UPDATE").ToListAsync(ct)).SingleOrDefault();
    }

    public async Task<SavingsGoal?> AutomaticGoalAsync(Guid owner, Guid fundingAccount, CancellationToken ct) =>
        (await db.Goals.FromSqlInterpolated($"SELECT * FROM banking.goals WHERE \"OwnerId\" = {owner} AND \"FundingAccountId\" = {fundingAccount} AND NOT \"Archived\" AND \"Mode\" <> 'Off' ORDER BY \"Id\" FOR UPDATE").ToListAsync(ct)).SingleOrDefault();

    public Task<BankAccount?> SavingsAccountAsync(Guid owner, Guid id, CancellationToken ct) =>
        ReadAsync(() => db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id && a.OwnerId == owner && a.Kind == AccountKind.Savings, ct));

    public async Task<ExchangeQuote?> QuoteAsync(Guid owner, Guid id, CancellationToken ct) =>
        (await db.Quotes.FromSqlInterpolated($"SELECT * FROM banking.exchange_quotes WHERE \"Id\" = {id} AND \"OwnerId\" = {owner} FOR UPDATE").ToListAsync(ct)).SingleOrDefault();

    private static readonly TransactionKind[] SpendingKinds =
        [TransactionKind.Purchase, TransactionKind.MobileTopUp, TransactionKind.LoanRepayment, TransactionKind.CashWithdrawal];
    private static readonly TransactionKind[] TransferKinds =
        [TransactionKind.InternalTransfer, TransactionKind.IbanTransfer, TransactionKind.CardTransfer];

    // Compensated operations and their reversals cancel out, so neither belongs in a report.
    private IQueryable<BankTransaction> Reported(DateTimeOffset from, DateTimeOffset until) => db.Transactions.AsNoTracking()
        .Where(t => t.Status == TransactionStatus.Completed && t.CreatedAt >= from && t.CreatedAt < until
            && t.Kind != TransactionKind.Compensation
            && !db.AdminAudit.Any(a => a.RelatedTransactionId == t.Id && a.Action == "TransactionCompensation"));

    private IQueryable<BankTransaction> Spending(IQueryable<BankTransaction> rows, Guid owner) => rows.Where(t =>
        t.InitiatorId == owner && SpendingKinds.Contains(t.Kind)
        || TransferKinds.Contains(t.Kind) && db.Accounts.Any(a => a.Id == t.SourceAccountId && a.OwnerId == owner)
            && !db.Accounts.Any(a => a.Id == t.DestinationAccountId && a.OwnerId == owner));

    private IQueryable<BankTransaction> Income(IQueryable<BankTransaction> rows, Guid owner) => rows.Where(t =>
        t.InitiatorId == owner && t.Kind == TransactionKind.TopUp
        || TransferKinds.Contains(t.Kind) && db.Accounts.Any(a => a.Id == t.DestinationAccountId && a.OwnerId == owner)
            && !db.Accounts.Any(a => a.Id == t.SourceAccountId && a.OwnerId == owner));

    public Task<CategoryAmounts> CategoriesAsync(Guid owner, string currency, DateTimeOffset from, DateTimeOffset until, CancellationToken ct) =>
        ReadAsync(async () =>
        {
            var rows = Reported(from, until).Where(t => t.CurrencyCode == currency);
            return new CategoryAmounts(await Totals(Spending(rows, owner)), await Totals(Income(rows, owner)));

            async Task<IReadOnlyDictionary<string, decimal>> Totals(IQueryable<BankTransaction> selected) =>
                await selected.GroupBy(t => t.Category ?? "Other").Select(g => new { g.Key, Sum = g.Sum(t => (decimal)t.AmountMinorUnits) })
                    .ToDictionaryAsync(g => g.Key, g => g.Sum / 100m, ct);
        });

    public Task<IReadOnlyList<CurrencyAnalytics>> AnalyticsAsync(Guid owner, DateTimeOffset from, DateTimeOffset until, CancellationToken ct) =>
        ReadAsync<IReadOnlyList<CurrencyAnalytics>>(async () =>
        {
            await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            var result = new List<CurrencyAnalytics>();
            var period = Reported(from, until);
            foreach (var currency in Currency.Supported)
            {
                var balances = await db.Accounts.Where(a => a.OwnerId == owner && a.CurrencyCode == currency)
                    .GroupBy(a => a.Kind).Select(g => new { Kind = g.Key, Balance = g.Sum(a => (decimal)a.BalanceMinorUnits) }).ToListAsync(ct);
                var rows = period.Where(t => t.CurrencyCode == currency);
                var own = await rows.Where(t => t.InitiatorId == owner).GroupBy(_ => 1).Select(g => new
                {
                    Fees = g.Sum(t => (decimal)t.FeeMinorUnits),
                    Cashback = g.Sum(t => (decimal)t.CashbackMinorUnits),
                    Deposits = g.Sum(t => (t.Kind == TransactionKind.SavingsDeposit ? (decimal)t.AmountMinorUnits : 0) + t.SavedMinorUnits),
                    Withdrawals = g.Sum(t => t.Kind == TransactionKind.SavingsWithdrawal ? (decimal)t.AmountMinorUnits : 0),
                    ExchangedOut = g.Sum(t => t.Kind == TransactionKind.Exchange ? (decimal)t.AmountMinorUnits : 0),
                    Count = g.Count(t => t.Kind == TransactionKind.Purchase)
                }).SingleOrDefaultAsync(ct);
                var income = await Income(rows, owner).SumAsync(t => (decimal)t.AmountMinorUnits, ct);
                var expenses = await Spending(rows, owner).SumAsync(t => (decimal)t.AmountMinorUnits, ct);
                var exchangedIn = await period.Where(t => t.InitiatorId == owner && t.Kind == TransactionKind.Exchange && t.DestinationCurrency == currency)
                    .SumAsync(t => (decimal)(t.ReceivedMinorUnits ?? 0), ct);
                result.Add(new CurrencyAnalytics(currency,
                    balances.Where(b => b.Kind == AccountKind.Customer).Sum(b => b.Balance) / 100m,
                    balances.Where(b => b.Kind == AccountKind.Savings).Sum(b => b.Balance) / 100m,
                    income / 100m, expenses / 100m,
                    (own?.Fees ?? 0) / 100m, (own?.Cashback ?? 0) / 100m, (own?.Deposits ?? 0) / 100m,
                    (own?.Withdrawals ?? 0) / 100m, (own?.ExchangedOut ?? 0) / 100m, exchangedIn / 100m, own?.Count ?? 0));
            }
            await snapshot.CommitAsync(ct);
            return result;
        });

    public void Add(SavingsGoal goal) => db.Goals.Add(goal);
    public void Add(ExchangeQuote quote) => db.Quotes.Add(quote);
}
