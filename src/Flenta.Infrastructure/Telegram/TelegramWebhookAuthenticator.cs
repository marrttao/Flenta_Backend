using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Flenta.Application.Abstractions.Telegram;

namespace Flenta.Infrastructure.Telegram;

public sealed class TelegramWebhookAuthenticator(
    IOptions<TelegramOptions> options) : ITelegramWebhookAuthenticator
{
    public bool Verify(string suppliedSecret)
    {
        var expected = options.Value.WebhookSecret;

        if (!options.Value.Enabled ||
            !options.Value.Configured ||
            string.IsNullOrEmpty(suppliedSecret))
        {
            return false;
        }

        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var suppliedBytes = Encoding.UTF8.GetBytes(suppliedSecret);

        try
        {
            return expectedBytes.Length == suppliedBytes.Length
                && CryptographicOperations.FixedTimeEquals(
                    expectedBytes,
                    suppliedBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(expectedBytes);
            CryptographicOperations.ZeroMemory(suppliedBytes);
        }
    }
}
