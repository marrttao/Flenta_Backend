
namespace Flenta.Application.Abstractions.Telegram;

public sealed record TelegramRecoveryTarget(
    Guid UserId,
    long ChatId);

public enum TelegramRecoveryCreationResult
{
    Created,
    NotLinked,
    Cooldown,
    LimitReached
}

public interface ITelegramPasswordRecoveryRepository
{
    Task<TelegramRecoveryTarget?> FindRecoveryTargetByPhoneAsync(
        string phoneNumber,
        CancellationToken cancellationToken);

    Task<TelegramRecoveryCreationResult> CreateOrReplaceRecoveryAsync(
        Guid userId,
        string codeHash,
        DateTimeOffset now,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken);

    Task<bool> TryConsumeRecoveryAsync(
        Guid userId,
        string codeHash,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<bool> VerifyRecoveryAsync(
        Guid userId, string codeHash,
        DateTimeOffset now, CancellationToken cancellationToken);
}
