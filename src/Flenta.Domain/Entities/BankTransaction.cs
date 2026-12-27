using System.Security.Cryptography;
using Flenta.Domain.Exceptions;
using Flenta.Domain.ValueObjects;

namespace Flenta.Domain.Entities;

public enum TransactionKind { TopUp, InternalTransfer, IbanTransfer, SavingsDeposit, SavingsWithdrawal, Purchase, Exchange, AdminAdjustment, MobileTopUp, LoanRepayment, CardTransfer, Compensation, CashWithdrawal }
public enum TransactionStatus { Pending, Completed, Rejected }

public sealed class BankTransaction : Entity
{
    private BankTransaction() : base(Guid.NewGuid()) { }
    public BankTransaction(Guid initiatorId, Guid idempotencyKey, string fingerprint, TransactionKind kind, Guid sourceAccountId,
        Guid? destinationAccountId, string? destinationIban, Money amount, Money fee, DateTimeOffset now, string currency = "UAH") : base(Guid.NewGuid())
    {
        amount.RequirePositive();
        InitiatorId = initiatorId;
        IdempotencyKey = idempotencyKey;
        RequestFingerprint = fingerprint;
        Kind = kind;
        SourceAccountId = sourceAccountId;
        DestinationAccountId = destinationAccountId;
        DestinationIban = destinationIban;
        AmountMinorUnits = amount.MinorUnits;
        FeeMinorUnits = fee.MinorUnits;
        CreatedAt = now;
        CurrencyCode = Currency.Parse(currency);
        Reference = $"FL-{now.UtcDateTime:yyyyMMdd}-{RandomNumberGenerator.GetInt32(10_000_000, 100_000_000)}";
    }

    public string? Category { get; private set; }
    public string? Merchant { get; private set; }
    public string? Reference { get; private set; }
    public Guid? CardId { get; private set; }

    public void DescribeMetadata(string? category, string? merchant, Guid? cardId)
    {
        EnsurePending();
        Category = NormalizeCategory(category);
        Merchant = NormalizeMerchant(merchant);
        CardId = cardId;
    }

    private static string? NormalizeCategory(string? value)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (text.Length > 32 || text.Any(char.IsControl))
            throw new DomainValidationException("transaction.invalid_category", "Category must be up to 32 characters.");
        return text;
    }

    private static string? NormalizeMerchant(string? value)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (text.Length > 120 || text.Any(char.IsControl))
            throw new DomainValidationException("transaction.invalid_merchant", "Merchant must be up to 120 characters.");
        return text;
    }

    public Guid InitiatorId { get; private set; }
    public Guid IdempotencyKey { get; private set; }
    public string RequestFingerprint { get; private set; } = "";
    public TransactionKind Kind { get; private set; }
    public TransactionStatus Status { get; private set; }
    public Guid SourceAccountId { get; private set; }
    public Guid? DestinationAccountId { get; private set; }
    public string? DestinationIban { get; private set; }
    public long AmountMinorUnits { get; private set; }
    public long FeeMinorUnits { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }
    public string? FailureCode { get; private set; }
    public string CurrencyCode { get; private set; } = "UAH";
    public string? DestinationCurrency { get; private set; }
    public long? ReceivedMinorUnits { get; private set; }
    public decimal? ExchangeRate { get; private set; }
    public DateOnly? RateDate { get; private set; }
    public long CashbackMinorUnits { get; private set; }
    public long SavedMinorUnits { get; private set; }
    public Guid? GoalId { get; private set; }
    public string? Memo { get; private set; }
    public static string? NormalizeMemo(string? memo) { var value = memo?.Trim(); if (value?.Length > 280 || value?.Any(char.IsControl) == true) throw new DomainValidationException("transaction.invalid_memo", "Use a message of up to 280 characters."); return string.IsNullOrEmpty(value) ? null : value; }
    public void DescribeMemo(string? memo) { EnsurePending(); Memo = NormalizeMemo(memo); }
    public string? SavingsSkipReason { get; private set; }

    public void DescribeExchange(string destinationCurrency, Money received, decimal rate, DateOnly rateDate)
    {
        EnsurePending();
        received.RequirePositive();
        if (Kind is not (TransactionKind.Exchange or TransactionKind.Compensation) || rate <= 0 || CurrencyCode == Currency.Parse(destinationCurrency))
            throw new DomainValidationException("exchange.invalid", "Invalid exchange details.");
        DestinationCurrency = destinationCurrency;
        ReceivedMinorUnits = received.MinorUnits;
        ExchangeRate = rate;
        RateDate = rateDate;
    }

    public void DescribeSavings(Guid goalId) { EnsurePending(); GoalId = goalId; }
    public void DescribePurchase(Money cashback, Money saved, Guid? goalId, string? skipReason)
    {
        EnsurePending();
        CashbackMinorUnits = cashback.MinorUnits;
        SavedMinorUnits = saved.MinorUnits;
        GoalId = goalId;
        SavingsSkipReason = skipReason;
    }

    public void Complete(IReadOnlyList<LedgerEntry> entries, DateTimeOffset now)
    {
        EnsurePending();
        if (entries.Count < 2 || entries.Any(e => e.TransactionId != Id || e.AmountMinorUnits == 0)
            || entries.Select(e => e.AccountId).Distinct().Count() != entries.Count
            || entries.GroupBy(e => e.CurrencyCode).Any(g => g.Count() < 2 || g.Sum(e => (decimal)e.AmountMinorUnits) != 0))
            throw new DomainValidationException("ledger.unbalanced", "Posting entries must balance to zero for this transaction.");
        Status = TransactionStatus.Completed;
        FinishedAt = now;
    }

    public void Reject(string code, DateTimeOffset now)
    {
        EnsurePending();
        FailureCode = code;
        CashbackMinorUnits = 0;
        SavedMinorUnits = 0;
        SavingsSkipReason = null;
        Status = TransactionStatus.Rejected;
        FinishedAt = now;
    }

    private void EnsurePending()
    {
        if (Status != TransactionStatus.Pending) throw new DomainValidationException("transaction.finalized", "A finalized transaction cannot change status.");
    }
}

public sealed class LedgerEntry : Entity
{
    private LedgerEntry() : base(Guid.NewGuid()) { }
    public LedgerEntry(Guid transactionId, Guid accountId, long amountMinorUnits, DateTimeOffset now, string currency = "UAH") : base(Guid.NewGuid())
    {
        TransactionId = transactionId;
        AccountId = accountId;
        AmountMinorUnits = amountMinorUnits;
        CreatedAt = now;
        CurrencyCode = Currency.Parse(currency);
    }
    public Guid TransactionId { get; private set; }
    public Guid AccountId { get; private set; }
    public long AmountMinorUnits { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string CurrencyCode { get; private set; } = "UAH";
}
