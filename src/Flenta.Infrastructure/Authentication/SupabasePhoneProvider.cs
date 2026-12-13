using Flenta.Application.Abstractions;
using Flenta.Application.Features.Auth;

namespace Flenta.Infrastructure.Authentication;

internal sealed class SupabasePhoneProvider(SupabaseAuthClient client) : IPhoneProvider
{
    public async Task RegisterAsync(string phone, string password, string name, CancellationToken ct)
    {
        var response = await client.SendAsync(HttpMethod.Post, "signup",
            new { phone, password, channel = "sms", data = new { display_name = name } }, null, ct);
        // An auto-confirmed project cannot enforce possession of the phone.
        if (response.ValueKind != System.Text.Json.JsonValueKind.Object || response.TryGetProperty("access_token", out _))
            throw SupabaseAuthClient.Unavailable();
        _ = SupabaseAuthClient.ReadUser(response);
    }

    public async Task RecoverAsync(string phone, CancellationToken ct)
    {
        try
        {
            await client.SendAsync(HttpMethod.Post, "otp", new { phone, create_user = false, channel = "sms" }, null, ct);
        }
        catch (ApplicationFailureException e) when (e.Code is "auth.user_not_found" or "auth.registration_disabled")
        {
            // Return the same response for unknown numbers.
        }
    }

    public async Task<AuthSession> VerifyAsync(string phone, string code, CancellationToken ct) =>
        SupabaseAuthClient.ReadSession(await client.SendAsync(HttpMethod.Post, "verify",
            new { phone, token = code, type = "sms" }, null, ct));

    public async Task ChangeAsync(string token, string phone, CancellationToken ct) =>
        await client.SendAsync(HttpMethod.Put, "user", new { phone, channel = "sms" }, token, ct);

    public async Task VerifyChangeAsync(string token, string phone, string code, CancellationToken ct) =>
        await client.SendAsync(HttpMethod.Post, "verify", new { phone, token = code, type = "phone_change" }, token, ct);
}
