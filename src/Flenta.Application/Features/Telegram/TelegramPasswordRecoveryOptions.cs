
namespace Flenta.Application.Features.Telegram;

public sealed class TelegramPasswordRecoveryOptions
{
    public string HmacKey { get; set; } = "";

    public byte[] GetKey()
    {
        if (string.IsNullOrWhiteSpace(HmacKey))
            throw new InvalidOperationException(
                "Telegram password recovery HMAC key is not configured.");

        byte[] key;

        try
        {
            key = Convert.FromBase64String(HmacKey);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException(
                "Telegram password recovery HMAC key must be valid Base64.");
        }

        if (key.Length != 32)
            throw new InvalidOperationException(
                "Telegram password recovery HMAC key must contain 32 bytes.");

        return key;
    }
}
