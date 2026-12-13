namespace Flenta.Infrastructure.Persistence.Banking;

public sealed class TelegramProcessedUpdate
{
    private TelegramProcessedUpdate() { }

    public TelegramProcessedUpdate(
        long updateId,
        DateTimeOffset leaseExpiresAt)
    {
        UpdateId = updateId;
        LeaseExpiresAt = leaseExpiresAt;
    }

    public long UpdateId { get; private set; }

    public DateTimeOffset LeaseExpiresAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public void RenewLease(DateTimeOffset leaseExpiresAt)
    {
        LeaseExpiresAt = leaseExpiresAt;
    }

    public void MarkProcessed(DateTimeOffset processedAt)
    {
        ProcessedAt = processedAt;
    }
}