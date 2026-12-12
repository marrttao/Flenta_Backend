namespace Flenta.Application.Abstractions.Telegram;

public interface ITelegramWebhookAuthenticator
{
    bool Verify(string suppliedSecret);
}