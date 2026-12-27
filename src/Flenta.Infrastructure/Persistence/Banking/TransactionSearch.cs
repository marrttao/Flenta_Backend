using System.Globalization;
using Flenta.Application.Abstractions.Banking;
using Flenta.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Flenta.Infrastructure.Persistence.Banking;

internal static class TransactionSearch
{
    private static readonly Dictionary<TransactionKind, string> Names = new()
    {
        [TransactionKind.TopUp] = "Top up Поповнення рахунку",
        [TransactionKind.InternalTransfer] = "Internal transfer Внутрішній переказ",
        [TransactionKind.IbanTransfer] = "IBAN transfer Переказ за IBAN",
        [TransactionKind.CardTransfer] = "Card transfer Переказ на картку",
        [TransactionKind.MobileTopUp] = "Mobile top-up Поповнення мобільного",
        [TransactionKind.LoanRepayment] = "Loan repayment Погашення кредиту",
        [TransactionKind.Purchase] = "Purchase Покупка",
        [TransactionKind.CashWithdrawal] = "Cash withdrawal Зняття готівки",
        [TransactionKind.SavingsDeposit] = "Savings deposit Поповнення скарбнички",
        [TransactionKind.SavingsWithdrawal] = "Savings withdrawal Зняття зі скарбнички",
        [TransactionKind.Exchange] = "Currency exchange Обмін валют",
        [TransactionKind.Compensation] = "Compensation Компенсація",
        [TransactionKind.AdminAdjustment] = "Balance adjustment Коригування балансу"
    };

    public static IQueryable<BankTransaction> Filter(this IQueryable<BankTransaction> rows,
        BankingDbContext db, Guid owner, TransactionFilter? filter)
    {
        if (filter == null) return rows;
        if (filter.From is { } from) rows = rows.Where(t => t.CreatedAt >= from);
        if (filter.Until is { } until) rows = rows.Where(t => t.CreatedAt < until);
        if (filter.Kind is { } type) rows = rows.Where(t => t.Kind == type);
        if (filter.Status is { } status) rows = rows.Where(t => t.Status == status);
        if (filter.Category is { } category) rows = rows.Where(t => t.Category == category);
        if (filter.CardId is { } card) rows = rows.Where(t => t.CardId == card);
        if (filter.Direction == "incoming")
            rows = rows.Where(t => t.DestinationAccountId != null && db.Accounts.Any(a => a.Id == t.DestinationAccountId && a.OwnerId == owner));
        else if (filter.Direction == "outgoing")
            rows = rows.Where(t => db.Accounts.Any(a => a.Id == t.SourceAccountId && a.OwnerId == owner));
        var text = filter.Query;
        if (text.Length == 0) return rows;

        var kinds = Names.Where(pair => pair.Value.Contains(text, StringComparison.OrdinalIgnoreCase)
                || pair.Key.ToString().Contains(text, StringComparison.OrdinalIgnoreCase))
            .Select(pair => pair.Key).ToArray();
        var pattern = "%" + text.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
        var number = text.Replace(" ", "").Replace("\u00a0", "").Replace(',', '.');
        long? amount = decimal.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            && value <= long.MaxValue / 100m && decimal.Round(value, 2) == value ? (long)(value * 100) : null;
        var recipients = db.SavedRecipients.Where(r => r.OwnerId == owner && EF.Functions.ILike(r.Name, pattern, "!"));
        return rows.Where(t => kinds.Contains(t.Kind) || t.AmountMinorUnits == amount
            || (t.Memo != null && EF.Functions.ILike(t.Memo, pattern, "!"))
            || (t.Merchant != null && EF.Functions.ILike(t.Merchant, pattern, "!"))
            || (t.Reference != null && EF.Functions.ILike(t.Reference, pattern, "!"))
            || (t.FailureCode != null && EF.Functions.ILike(t.FailureCode, pattern, "!"))
            || (t.DestinationIban != null && (EF.Functions.ILike(t.DestinationIban, pattern, "!")
                || recipients.Any(r => r.Iban == t.DestinationIban)))
            || (t.DestinationAccountId != null && db.Accounts.Any(a => a.Id == t.DestinationAccountId
                && a.Iban != null && recipients.Any(r => r.Iban == a.Iban))));
    }
}
