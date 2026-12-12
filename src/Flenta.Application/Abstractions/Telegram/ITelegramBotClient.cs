
namespace Flenta.Application.Abstractions.Telegram;

public interface ITelegramBotClient
{
    Task SendTextMessageAsync(
        long chatId,
        string text,
        CancellationToken cancellationToken = default);

    Task SendContactRequestAsync(
        long chatId,
        string text,
        CancellationToken cancellationToken = default);
}
