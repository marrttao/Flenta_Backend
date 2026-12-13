using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Flenta.Application.Abstractions.Telegram;

namespace Flenta.Infrastructure.Telegram;

public sealed class TelegramBotClient(
    HttpClient httpClient,
    IOptions<TelegramOptions> options) : ITelegramBotClient
{
    public Task SendTextMessageAsync(
        long chatId,
        string text,
        CancellationToken cancellationToken = default)
    {
        return SendMessageAsync(chatId, text, null, cancellationToken);
    }

    public Task SendContactRequestAsync(
        long chatId,
        string text,
        CancellationToken cancellationToken = default)
    {
        var keyboard = new
        {
            keyboard = new[]
            {
                new[]
                {
                    new
                    {
                        text = "Share contact",
                        request_contact = true
                    }
                }
            },
            resize_keyboard = true,
            one_time_keyboard = true
        };

        return SendMessageAsync(chatId, text, keyboard, cancellationToken);
    }

    private async Task SendMessageAsync(
        long chatId,
        string text,
        object? replyMarkup,
        CancellationToken cancellationToken)
    {
        var settings = options.Value;

        if (!settings.Enabled || !settings.Configured)
            throw new InvalidOperationException(
                "Telegram integration is not configured.");

        if (chatId <= 0)
            throw new ArgumentOutOfRangeException(nameof(chatId));

        if (string.IsNullOrWhiteSpace(text) || text.Length > 4096)
            throw new ArgumentException(
                "Telegram message must contain 1-4096 characters.",
                nameof(text));

        var requestUri = new Uri(
            httpClient.BaseAddress!,
            $"/bot{settings.BotToken}/sendMessage");

        var payload = new Dictionary<string, object?>
        {
         ["chat_id"] = chatId,
         ["text"] = text
        };

        if (replyMarkup is not null)
           payload["reply_markup"] = replyMarkup;

    using var response = await httpClient.PostAsJsonAsync(
    requestUri,
    payload,
    cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
        var errorBody = await response.Content.ReadAsStringAsync(
           cancellationToken);

        throw new HttpRequestException(
            $"Telegram Bot API returned HTTP {(int)response.StatusCode} " +
           $"{response.StatusCode}: {errorBody}");
        }

        await using var stream =
            await response.Content.ReadAsStreamAsync(cancellationToken);

        using var json = await JsonDocument.ParseAsync(
            stream,
            cancellationToken: cancellationToken);

        if (!json.RootElement.TryGetProperty("ok", out var ok)
            || ok.ValueKind != JsonValueKind.True)
        {
            throw new HttpRequestException(
                "Telegram Bot API rejected the request.");
        }
    }
}
