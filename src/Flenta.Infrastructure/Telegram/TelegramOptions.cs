namespace Flenta.Infrastructure.Telegram;

public sealed class TelegramOptions
{
    public bool Enabled { get; set; }
    public string BotToken { get; set; } = "";
    public string WebhookSecret { get; set; } = "";

    public bool Configured =>
        IsValidBotToken(BotToken) &&
        IsValidWebhookSecret(WebhookSecret);

    private static bool IsValidBotToken(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 256)
            return false;

        var separator = value.IndexOf(':');

        return separator > 0
            && separator < value.Length - 1
            && value[..separator].All(char.IsAsciiDigit)
            && value.All(c => char.IsAsciiLetterOrDigit(c) || c is ':' or '_' or '-');
    }

    private static bool IsValidWebhookSecret(string value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length <= 256
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
}