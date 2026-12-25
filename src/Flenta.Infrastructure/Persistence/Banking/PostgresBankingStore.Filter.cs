using Flenta.Application.Abstractions.Banking;
using Flenta.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Flenta.Infrastructure.Persistence.Banking;

internal sealed partial class PostgresBankingStore
{
    internal static IQueryable<BankTransaction> Filter(IQueryable<BankTransaction> query, BankingDbContext db, Guid owner, TransactionFilter? filter)
    {
        if (filter is null) return query;

        if (!string.IsNullOrEmpty(filter.Query))
        {
            var text = filter.Query;
            var like = $"%{text}%";
            if (long.TryParse(text, out var amount))
            {
                query = query.Where(t => t.AmountMinorUnits == amount * 100
                    || (t.Merchant != null && EF.Functions.ILike(t.Merchant, like))
                    || (t.Reference != null && EF.Functions.ILike(t.Reference, like))
                    || (t.Memo != null && EF.Functions.ILike(t.Memo, like)));
            }
            else
            {
                query = query.Where(t =>
                    (t.Merchant != null && EF.Functions.ILike(t.Merchant, like))
                    || (t.Reference != null && EF.Functions.ILike(t.Reference, like))
                    || (t.Memo != null && EF.Functions.ILike(t.Memo, like))
                    || (t.FailureCode != null && EF.Functions.ILike(t.FailureCode, like)));
            }
        }

        if (filter.From is { } from) query = query.Where(t => t.CreatedAt >= from);
        if (filter.Until is { } until) query = query.Where(t => t.CreatedAt < until);
        if (filter.Kind is { } kind) query = query.Where(t => t.Kind == kind);
        if (filter.Status is { } status) query = query.Where(t => t.Status == status);
        if (filter.Category is not null) query = query.Where(t => t.Category == filter.Category);
        if (filter.CardId is { } cardId) query = query.Where(t => t.CardId == cardId);

        if (filter.Direction is not null)
        {
            var incoming = filter.Direction == "incoming";
            query = incoming
                ? query.Where(t => t.DestinationAccountId != null && db.Accounts.Any(a => a.Id == t.DestinationAccountId && a.OwnerId == owner))
                : query.Where(t => t.SourceAccountId != Guid.Empty && db.Accounts.Any(a => a.Id == t.SourceAccountId && a.OwnerId == owner));
        }

        return query;
    }
}