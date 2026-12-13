
namespace Flenta.Infrastructure.Persistence.Banking;

public sealed class TelegramLink
{
    private TelegramLink() { }

    public TelegramLink(
        Guid userId,
        long telegramUserId,
        long chatId,
        string? phoneNumber,
        string? username,
        DateTimeOffset linkedAt)
    {
        UserId = userId;
        TelegramUserId = telegramUserId;
        ChatId = chatId;
        PhoneNumber = phoneNumber;
        Username = username;
        LinkedAt = linkedAt;
    }

    public Guid UserId { get; private set; }
    public long TelegramUserId { get; private set; }
    public long ChatId { get; private set; }
    public string? PhoneNumber { get; private set; }
    public string? Username { get; private set; }
    public DateTimeOffset LinkedAt { get; private set; }
}
