
namespace Flenta.Infrastructure.Persistence.Banking;

public sealed class TelegramPasswordRecovery
{
    private TelegramPasswordRecovery() { }

    public TelegramPasswordRecovery(
        Guid userId,
        string codeHash,
        DateTimeOffset now,
        DateTimeOffset expiresAt)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("User ID cannot be empty.", nameof(userId));

        UserId = userId;
        Issue(codeHash, now, expiresAt);
        WindowStartedAt = now;
        RequestsInWindow = 1;
    }

    public Guid UserId { get; private set; }
    public string CodeHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public int FailedAttempts { get; private set; }
    public DateTimeOffset? ConsumedAt { get; private set; }

    public DateTimeOffset LastRequestedAt { get; private set; }
    public DateTimeOffset WindowStartedAt { get; private set; }
    public int RequestsInWindow { get; private set; }

    public bool CanRequest(DateTimeOffset now)
    {
        if (now - LastRequestedAt < TimeSpan.FromSeconds(60))
            return false;

        return now - WindowStartedAt >= TimeSpan.FromHours(1)
            || RequestsInWindow < 3;
    }

    public void Issue(
        string codeHash,
        DateTimeOffset now,
        DateTimeOffset expiresAt)
    {
        if (string.IsNullOrWhiteSpace(codeHash) || codeHash.Length != 64)
            throw new ArgumentException("A valid code hash is required.", nameof(codeHash));

        if (expiresAt <= now)
            throw new ArgumentException("Expiration must be after creation.");

        if (UserId != Guid.Empty)
        {
            if (now - WindowStartedAt >= TimeSpan.FromHours(1))
            {
                WindowStartedAt = now;
                RequestsInWindow = 0;
            }

            RequestsInWindow++;
        }

        CodeHash = codeHash;
        CreatedAt = now;
        ExpiresAt = expiresAt;
        FailedAttempts = 0;
        ConsumedAt = null;
        LastRequestedAt = now;
    }

    public bool IsUsable(DateTimeOffset now) =>
        ConsumedAt is null &&
        ExpiresAt > now &&
        FailedAttempts < 5;

    public void RegisterFailedAttempt()
    {
        if (FailedAttempts < 5)
            FailedAttempts++;
    }

    public void Consume(DateTimeOffset now)
    {
        ConsumedAt = now;
    }
}
