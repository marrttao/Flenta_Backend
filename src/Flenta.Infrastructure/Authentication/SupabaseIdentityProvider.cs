using System.Globalization;
using System.Text.Json;
using Flenta.Application.Abstractions;
using Flenta.Application.Features.Auth;

namespace Flenta.Infrastructure.Authentication;

internal sealed class SupabaseIdentityProvider(SupabaseAuthClient client) : IIdentityProvider
{
    public async Task<RegistrationResult> RegisterAsync(string email, string password, string displayName, string codeChallenge, CancellationToken cancellationToken, string? contactPhone = null)
    {
        var result = await client.SendAsync(HttpMethod.Post, "signup?redirect_to=" + Uri.EscapeDataString(client.RedirectTo("/auth/confirm-email")),
            new { email, password, data = new { display_name = displayName, contact_phone = contactPhone }, code_challenge = codeChallenge, code_challenge_method = "s256" }, null, cancellationToken);
        return ReadRegistration(result);
    }

    public async Task<AuthSession> LoginAsync(string email, string password, CancellationToken cancellationToken) =>
        SupabaseAuthClient.ReadSession(await client.SendAsync(HttpMethod.Post, "token?grant_type=password", email.StartsWith('+') ? new { phone = email, password } : new { email, password }, null, cancellationToken));

    public async Task<AuthSession> RefreshAsync(string refreshToken, CancellationToken cancellationToken) =>
        SupabaseAuthClient.ReadSession(await client.SendAsync(HttpMethod.Post, "token?grant_type=refresh_token", new { refresh_token = refreshToken }, null, cancellationToken));

    public async Task<AuthSession> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken cancellationToken) =>
        SupabaseAuthClient.ReadSession(await client.SendAsync(HttpMethod.Post, "token?grant_type=pkce", new { auth_code = code, code_verifier = codeVerifier }, null, cancellationToken));

    public async Task SendRecoveryEmailAsync(string email, CancellationToken cancellationToken)
    {
        await client.SendAsync(HttpMethod.Post, "recover", new { email }, null, cancellationToken);
    }

    public async Task<AuthSession> VerifyRecoveryCodeAsync(string email, string code, CancellationToken cancellationToken) =>
        SupabaseAuthClient.ReadSession(await client.SendAsync(
            HttpMethod.Post, "verify", new { email, token = code, type = "recovery" }, null, cancellationToken));

    public async Task ChangePasswordAsync(string accessToken, string newPassword, CancellationToken cancellationToken)
    {
        await client.SendAsync(HttpMethod.Put, "user", new { password = newPassword }, accessToken, cancellationToken);
    }

    public async Task LogoutAsync(string accessToken, CancellationToken cancellationToken)
    {
        await client.SendAsync(HttpMethod.Post, "logout?scope=local", null, accessToken, cancellationToken);
    }

    public async Task<RegistrationResult> RegisterPendingAsync(string email, string password, string displayName,
        string fullName, DateOnly dateOfBirth, string? contactPhone, CancellationToken cancellationToken)
    {
        // The public signup leaves the address unconfirmed until its owner enters the emailed code.
        var data = new
        {
            display_name = displayName,
            full_name = fullName,
            date_of_birth = dateOfBirth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            contact_phone = contactPhone
        };
        return ReadRegistration(await client.SendAsync(HttpMethod.Post, "signup", new { email, password, data }, null, cancellationToken));
    }

    public async Task<AuthSession> VerifyRegistrationCodeAsync(string email, string code, CancellationToken cancellationToken) =>
        SupabaseAuthClient.ReadSession(await client.SendAsync(
            HttpMethod.Post, "verify", new { email, token = code, type = "signup" }, null, cancellationToken));

    public async Task ResendRegistrationCodeAsync(string email, CancellationToken cancellationToken)
    {
        await client.SendAsync(HttpMethod.Post, "resend", new { email, type = "signup" }, null, cancellationToken);
    }

    private static RegistrationResult ReadRegistration(JsonElement result)
    {
        if (result.ValueKind != JsonValueKind.Object) throw SupabaseAuthClient.Unavailable();
        if (result.TryGetProperty("access_token", out var token) && token.ValueKind != JsonValueKind.Null)
            return new RegistrationResult(false, SupabaseAuthClient.ReadSession(result));
        _ = SupabaseAuthClient.ReadUser(result);
        return new RegistrationResult(true, null);
    }
}
