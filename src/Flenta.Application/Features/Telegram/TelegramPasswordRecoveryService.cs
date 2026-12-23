using Flenta.Application.Features.Auth;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Flenta.Application.Abstractions;
using Flenta.Application.Abstractions.Telegram;
using Flenta.Domain.Exceptions;
using Microsoft.Extensions.Options;

namespace Flenta.Application.Features.Telegram;

public sealed class TelegramPasswordRecoveryService(
    ITelegramPasswordRecoveryRepository repository,
    ITelegramBotClient botClient,
    IClock clock,
    IOptions<TelegramPasswordRecoveryOptions> options,
    ISupabasePasswordReset passwordReset)
{
    private static readonly TimeSpan CodeLifetime =
        TimeSpan.FromMinutes(5);

    public async Task RequestCodeAsync(
        string phoneNumber,
        CancellationToken cancellationToken)
    {
        var target = await repository.FindRecoveryTargetByPhoneAsync(
            phoneNumber.Trim(),
            cancellationToken);

        if (target is null)
            return;

        var code = RandomNumberGenerator
            .GetInt32(0, 1_000_000)
            .ToString("D6", CultureInfo.InvariantCulture);

        var now = clock.UtcNow;
        var expiresAt = now.Add(CodeLifetime);

        var codeHash = CreateCodeHash(target.UserId, code);

        var result = await repository.CreateOrReplaceRecoveryAsync(
            target.UserId,
            codeHash,
            now,
            expiresAt,
            cancellationToken);

        if (result != TelegramRecoveryCreationResult.Created)
            return;

        await botClient.SendTextMessageAsync(
            target.ChatId,
            $"Your Flenta password recovery code is: {code}\n\n" +
            "The code expires in 5 minutes. " +
            "If you did not request this code, ignore this message.",
            cancellationToken);
    }

    public async Task<Guid?> VerifyCodeAsync(
        string phoneNumber,
        string code,
        CancellationToken cancellationToken)
    {
        if (code.Length != 6 || !code.All(char.IsAsciiDigit))
            return null;

        var target = await repository.FindRecoveryTargetByPhoneAsync(
            phoneNumber.Trim(),
            cancellationToken);

        if (target is null)
            return null;

        var codeHash = CreateCodeHash(target.UserId, code);

        var consumed = await repository.TryConsumeRecoveryAsync(
            target.UserId,
            codeHash,
            clock.UtcNow,
            cancellationToken);

        return consumed ? target.UserId : null;
    }

    public async Task<bool> ResetPasswordAsync(
        string phoneNumber,
        string code,
        string newPassword,
        CancellationToken cancellationToken)
    {
        if (newPassword.Length is < 12 or > 128)
        {
            throw new DomainValidationException(
                "password.invalid_length",
                "Password must contain 12-128 characters.");
        }

        var userId = await VerifyCodeAsync(
            phoneNumber,
            code,
            cancellationToken);

        if (userId is null)
            return false;

        await passwordReset.SetPasswordAsync(
            userId.Value,
            newPassword,
            cancellationToken);

        return true;
    }

    private string CreateCodeHash(Guid userId, string code)
    {
        var key = options.Value.GetKey();

        var payload = Encoding.UTF8.GetBytes(
            $"{userId:N}:{code}");

        try
        {
            return Convert.ToHexString(
                HMACSHA256.HashData(key, payload));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(payload);
        }
    }

    public async Task<bool> CheckCodeAsync(
        string phoneNumber,
        string code,
        CancellationToken cancellationToken)
    {
        if (code.Length != 6 || !code.All(char.IsAsciiDigit))
            return false;

        var target = await repository.FindRecoveryTargetByPhoneAsync(
            phoneNumber.Trim(),
            cancellationToken);

        if (target is null)
            return false;

        var codeHash = CreateCodeHash(target.UserId, code);

        return await repository.VerifyRecoveryAsync(
            target.UserId,
            codeHash,
            clock.UtcNow,
            cancellationToken);
    }

    public async Task<AuthSession?> VerifyAndCreateSessionAsync(
        string phoneNumber,
        string code,
        CancellationToken cancellationToken)
    {
        var userId = await VerifyCodeAsync(phoneNumber, code, cancellationToken);
        if (userId is null)
            return null;

        return await passwordReset.CreateSessionAsync(
            userId.Value,
            cancellationToken);
    }
}
