
namespace Flenta.Infrastructure.Persistence.Banking;

public sealed class TelegramLinkToken
{
    private TelegramLinkToken()
    {
    }

    public TelegramLinkToken(
        Guid id,
        Guid userId,
        string tokenHash,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        Id = id;
        UserId = userId;
        TokenHash = tokenHash;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? ConsumedAt { get; private set; }

    public long? PendingTelegramUserId { get; private set; }

    public long? PendingChatId { get; private set; }

    public void Reserve(long telegramUserId, long chatId)
    {
        if (telegramUserId <= 0)
            throw new ArgumentOutOfRangeException(nameof(telegramUserId));

        if (chatId <= 0)
            throw new ArgumentOutOfRangeException(nameof(chatId));

        if (PendingTelegramUserId.HasValue || PendingChatId.HasValue)
            throw new InvalidOperationException("Telegram link token is already reserved.");

        PendingTelegramUserId = telegramUserId;
        PendingChatId = chatId;
    }

    public void Consume(DateTimeOffset consumedAt)
    {
        if (ConsumedAt.HasValue)
            throw new InvalidOperationException("Telegram link token has already been consumed.");

        ConsumedAt = consumedAt;
        PendingTelegramUserId = null;
        PendingChatId = null;
    }
}
