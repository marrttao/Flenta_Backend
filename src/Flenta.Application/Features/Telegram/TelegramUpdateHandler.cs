
using System.Security.Cryptography;
using System.Text;
using Flenta.Application.Abstractions;
using Flenta.Application.Abstractions.Telegram;

namespace Flenta.Application.Features.Telegram;

public sealed class TelegramUpdateHandler(
    ITelegramLinkRepository repository,
    ITelegramBotClient bot,
    IClock clock)
{
    private static readonly TimeSpan UpdateLeaseDuration =
        TimeSpan.FromMinutes(2);

    public async Task HandleAsync(
        TelegramUpdate update,
        CancellationToken ct)
    {
        if (update.UpdateId < 0)
            return;

        var now = clock.UtcNow;

        var acquired = await repository.TryAcquireUpdateAsync(
            update.UpdateId,
            now,
            now.Add(UpdateLeaseDuration),
            ct);

        if (!acquired)
            return;

        await HandleMessageAsync(update, ct);

        await repository.MarkUpdateProcessedAsync(
            update.UpdateId,
            clock.UtcNow,
            ct);
    }

    private async Task HandleMessageAsync(
        TelegramUpdate update,
        CancellationToken ct)
    {
        var message = update.Message;

        if (message?.From is null || message.Chat is null)
            return;

        if (!string.Equals(
            message.Chat.Type,
            "private",
            StringComparison.Ordinal))
            return;

        var telegramUserId = message.From.Id;
        var chatId = message.Chat.Id;

        if (telegramUserId <= 0 || chatId <= 0)
            return;

        if (!string.IsNullOrWhiteSpace(message.Text))
        {
            await HandleTextAsync(
                message.Text,
                telegramUserId,
                chatId,
                ct);

            return;
        }

        if (message.Contact is not null)
        {
            await HandleContactAsync(
                message.Contact,
                telegramUserId,
                chatId,
                message.From.Username,
                ct);
        }
    }

    private async Task HandleTextAsync(
        string text,
        long telegramUserId,
        long chatId,
        CancellationToken ct)
    {
        var parts = text.Split(
            ' ',
            2,
            StringSplitOptions.RemoveEmptyEntries |
            StringSplitOptions.TrimEntries);

        if (parts.Length != 2 ||
            !string.Equals(
                parts[0],
                "/start",
                StringComparison.Ordinal))
        {
            await bot.SendTextMessageAsync(
                chatId,
                "To link Telegram to Flenta, open the link from the Flenta app.",
                ct);

            return;
        }

        var token = parts[1];

        if (token.Length != 43 ||
            token.Any(c =>
                !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
        {
            await bot.SendTextMessageAsync(
                chatId,
                "The link is invalid. Create a new link in the Flenta app.",
                ct);

            return;
        }

        var tokenHash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(token)))
            .ToLowerInvariant();

        var result = await repository.ReserveLinkTokenAsync(
            tokenHash,
            telegramUserId,
            chatId,
            clock.UtcNow,
            ct);

        switch (result)
        {
            case TelegramLinkTokenReservationResult.Reserved:
                await bot.SendContactRequestAsync(
                    chatId,
                    "To link your Flenta account, verify ownership of your Telegram account by sending your contact information.",
                    ct);
                break;

            case TelegramLinkTokenReservationResult.AlreadyReserved:
                await bot.SendTextMessageAsync(
                    chatId,
                    "This link is already being used by another Telegram account. Create a new link in Flenta.",
                    ct);
                break;

            default:
                await bot.SendTextMessageAsync(
                    chatId,
                    "The link is invalid or has expired. Create a new link in the Flenta app.",
                    ct);
                break;
        }
    }

    private async Task HandleContactAsync(
        TelegramContact contact,
        long telegramUserId,
        long chatId,
        string? username,
        CancellationToken ct)
    {
        if (contact.UserId != telegramUserId)
        {
            await bot.SendTextMessageAsync(
                chatId,
                "You must submit your own contact information using the bot's button.",
                ct);

            return;
        }

        var phoneNumber = NormalizePhoneNumber(contact.PhoneNumber);

        if (phoneNumber is null)
        {
            await bot.SendTextMessageAsync(
                chatId,
                "The phone number is invalid. Please share your contact again using an international phone number.",
                ct);

            return;
        }

        var result = await repository.CompleteReservedLinkAsync(
            telegramUserId,
            chatId,
            phoneNumber,
            username,
            clock.UtcNow,
            ct);

        switch (result)
        {
            case TelegramLinkCompletionResult.Linked:
                await bot.SendTextMessageAsync(
                    chatId,
                    "Telegram has been successfully linked to your Flenta account!",
                    ct);
                break;

            case TelegramLinkCompletionResult.PhoneNumberAlreadyLinked:
                await bot.SendTextMessageAsync(
                    chatId,
                    "This phone number is already linked to another Flenta account.",
                    ct);
                break;

            case TelegramLinkCompletionResult.TelegramAccountAlreadyLinked:
            case TelegramLinkCompletionResult.UserAlreadyLinked:
                await bot.SendTextMessageAsync(
                    chatId,
                    "Another Telegram account is already linked to your Flenta account.",
                    ct);
                break;

            case TelegramLinkCompletionResult.ReservationMismatch:
                await bot.SendTextMessageAsync(
                    chatId,
                    "The link does not match the current request. Create a new link in the Flenta app.",
                    ct);
                break;

            default:
                await bot.SendTextMessageAsync(
                    chatId,
                    "The link is invalid or has expired. Create a new link in the Flenta app.",
                    ct);
                break;
        }
    }

    private static string? NormalizePhoneNumber(string? phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber))
            return null;

        var value = phoneNumber.Trim();

        var digits = new StringBuilder(value.Length);
        var hasLeadingPlus = value.StartsWith('+');

        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];

            if (char.IsAsciiDigit(c))
            {
                digits.Append(c);
                continue;
            }

            if (c is ' ' or '-' or '(' or ')')
                continue;

            if (c == '+' && i == 0)
                continue;

            return null;
        }

        if (digits.Length is < 8 or > 15)
            return null;

        return hasLeadingPlus
            ? $"+{digits}"
            : $"+{digits}";
    }
}
