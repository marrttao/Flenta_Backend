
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

    public async Task<TelegramLinkResponse> CreateLinkAsync(CancellationToken ct)
    {
        var userId = currentUser.Profile.Id;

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

        await repository.DeleteLinkTokensAsync(userId, ct);

        var result = await repository.CreateLinkTokenAsync(userId, tokenHash, now, expiresAt, ct);

        if (result == TelegramLinkTokenCreationResult.UserAlreadyLinked)
        {
            throw new ApplicationFailureException(
                FailureKind.Conflict,
                "telegram.already_linked",
                "A Telegram account is already linked to this user.");
        }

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
