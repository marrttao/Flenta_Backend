
using System.Security.Cryptography;
using System.Text;
using Flenta.Application.Abstractions;
using Flenta.Application.Abstractions.Telegram;
using Flenta.Application.Features.Auth;

namespace Flenta.Application.Features.Telegram;

public sealed record TelegramLinkResponse(
    string Url,
    DateTimeOffset ExpiresAt);

public sealed record TelegramLinkStatusResponse(
    bool IsLinked,
    string? Username,
    DateTimeOffset? LinkedAt);

public sealed class TelegramLinkService(
    ITelegramLinkRepository repository,
    ICurrentUser currentUser,
    IClock clock)
{
    private const string BotUsername = "FlentaVerificationBot";
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(10);

    // public async Task<TelegramLinkResponse> CreateLinkAsync(CancellationToken ct)
    // {
    //     var now = clock.UtcNow;
    //     var expiresAt = now.Add(TokenLifetime);

    //     var tokenBytes = RandomNumberGenerator.GetBytes(32);
    //     var token = Convert.ToBase64String(tokenBytes)
    //         .TrimEnd('=')
    //         .Replace('+', '-')
    //         .Replace('/', '_');

    //     var tokenHash = Convert.ToHexString(
    //         SHA256.HashData(Encoding.UTF8.GetBytes(token)))
    //         .ToLowerInvariant();

    //     await repository.DeleteLinkTokensAsync(currentUser.Profile.Id, ct);

    //     var result = await repository.CreateLinkTokenAsync(
    //         currentUser.Profile.Id,
    //         tokenHash,
    //         now,
    //         expiresAt,
    //         ct);

    //     if (result == TelegramLinkTokenCreationResult.UserAlreadyLinked)
    //     {
    //         throw new ApplicationFailureException(
    //             FailureKind.Conflict,
    //             "telegram.already_linked",
    //             "A Telegram account is already linked to this user.");
    //     }

    //     return new TelegramLinkResponse(
    //         $"https://t.me/{BotUsername}?start={token}",
    //         expiresAt);
    // }

    public async Task<TelegramLinkResponse> CreateLinkAsync(CancellationToken ct)
    {
        var userId = currentUser.Profile.Id;
        Console.WriteLine($"[CreateLinkAsync] START userId={userId}");

        var now = clock.UtcNow;
        var expiresAt = now.Add(TokenLifetime);

        var tokenBytes = RandomNumberGenerator.GetBytes(32);
        var token = Convert.ToBase64String(tokenBytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        var tokenHash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(token)))
            .ToLowerInvariant();

        Console.WriteLine($"[CreateLinkAsync] token generated prefix={token[..6]} len={token.Length} hashPrefix={tokenHash[..8]} expiresAt={expiresAt:O}");

        Console.WriteLine($"[CreateLinkAsync] calling DeleteLinkTokensAsync userId={userId}");
        try
        {
            await repository.DeleteLinkTokensAsync(userId, ct);
            Console.WriteLine($"[CreateLinkAsync] DeleteLinkTokensAsync OK userId={userId}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[CreateLinkAsync] DeleteLinkTokensAsync FAILED userId={userId} {ex.GetType().Name}: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
            throw;
        }

        Console.WriteLine($"[CreateLinkAsync] calling CreateLinkTokenAsync userId={userId}");
        TelegramLinkTokenCreationResult result;
        try
        {
            result = await repository.CreateLinkTokenAsync(userId, tokenHash, now, expiresAt, ct);
            Console.WriteLine($"[CreateLinkAsync] CreateLinkTokenAsync OK userId={userId} result={result}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[CreateLinkAsync] CreateLinkTokenAsync FAILED userId={userId} {ex.GetType().Name}: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
            throw;
        }

        if (result == TelegramLinkTokenCreationResult.UserAlreadyLinked)
        {
            Console.WriteLine($"[CreateLinkAsync] UserAlreadyLinked userId={userId}");
            throw new ApplicationFailureException(
                FailureKind.Conflict,
                "telegram.already_linked",
                "A Telegram account is already linked to this user.");
        }

        Console.WriteLine($"[CreateLinkAsync] DONE userId={userId}");
        return new TelegramLinkResponse(
            $"https://t.me/{BotUsername}?start={token}",
            expiresAt);
    }

    

    public async Task<TelegramLinkStatusResponse> GetStatusAsync(
        CancellationToken ct)
    {
        var link = await repository.GetLinkAsync(
            currentUser.Profile.Id,
            ct);

        if (link is null)
        {
            return new TelegramLinkStatusResponse(
                false,
                null,
                null);
        }

        return new TelegramLinkStatusResponse(
            true,
            link.Username,
            link.LinkedAt);
    }
    public async Task UnlinkAsync(CancellationToken ct)
        {
    await repository.UnlinkAsync(
        currentUser.Profile.Id,
        ct);
        }
}
