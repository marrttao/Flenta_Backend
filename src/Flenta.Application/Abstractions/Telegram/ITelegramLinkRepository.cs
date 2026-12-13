
namespace Flenta.Application.Abstractions.Telegram;

public enum TelegramLinkTokenCreationResult
{
    Created,
    UserAlreadyLinked
}

public enum TelegramLinkTokenReservationResult
{
    Reserved,
    InvalidOrExpired,
    AlreadyReserved
}

public enum TelegramLinkCompletionResult
{
    Linked,
    InvalidOrExpired,
    ReservationMismatch,
    TelegramAccountAlreadyLinked,
    UserAlreadyLinked
}

public interface ITelegramLinkRepository
{
    Task<TelegramLinkTokenCreationResult> CreateLinkTokenAsync(
        Guid userId,
        string tokenHash,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken);

    Task<TelegramLinkTokenReservationResult> ReserveLinkTokenAsync(
        string tokenHash,
        long telegramUserId,
        long chatId,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<TelegramLinkCompletionResult> CompleteLinkAsync(
        string tokenHash,
        long telegramUserId,
        long chatId,
        string? username,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<TelegramLinkCompletionResult> CompleteReservedLinkAsync(
        long telegramUserId,
        long chatId,
        string? username,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<bool> TryAcquireUpdateAsync(
        long updateId,
        DateTimeOffset now,
        DateTimeOffset leaseExpiresAt,
        CancellationToken cancellationToken);

    Task MarkUpdateProcessedAsync(
        long updateId,
        DateTimeOffset processedAt,
        CancellationToken cancellationToken);
}
