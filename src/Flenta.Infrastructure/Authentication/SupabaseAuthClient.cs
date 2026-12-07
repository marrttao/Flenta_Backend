using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Flenta.Application.Features.Auth;
using Flenta.Domain.Entities;
using Flenta.Domain.Exceptions;
using Flenta.Domain.ValueObjects;
using Flenta.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace Flenta.Infrastructure.Authentication;

internal sealed class SupabaseAuthClient(HttpClient client, IOptions<SupabaseOptions> options)
{
    public string RedirectTo(string path) => options.Value.FrontendUrl.TrimEnd('/') + path;

    public async Task<JsonElement> SendAsync(HttpMethod method, string path, object? body, string? token, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            throw new ApplicationFailureException(FailureKind.Unavailable, "auth.not_configured", "Authentication service is unavailable. Try again later.");
        }

        using var request = new HttpRequestMessage(method, settings.Url.TrimEnd('/') + "/auth/v1/" + path);
        request.Headers.Add("apikey", settings.PublishableKey);
        if (!string.IsNullOrEmpty(token)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body);

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var code = string.Empty;
                try
                {
                    using var error = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
                    if (error.RootElement.ValueKind == JsonValueKind.Object
                        && error.RootElement.TryGetProperty("error_code", out var value)
                        && value.ValueKind == JsonValueKind.String) code = value.GetString() ?? string.Empty;
                }
                catch (JsonException) { }
                throw MapError(response.StatusCode, code);
            }

            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(content)) return default;
            using var document = JsonDocument.Parse(content);
            if (document.RootElement.ValueKind != JsonValueKind.Object) throw Unavailable();
            return document.RootElement.Clone();
        }
        catch (HttpRequestException)
        {
            throw Unavailable();
        }
        catch (IOException)
        {
            throw Unavailable();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw Unavailable();
        }
        catch (JsonException)
        {
            throw Unavailable();
        }
    }

    public static UserProfile ReadUser(JsonElement user, string? validatedToken = null)
    {
        if (user.ValueKind != JsonValueKind.Object
            || !user.TryGetProperty("id", out var idElement) || idElement.ValueKind != JsonValueKind.String
            || !Guid.TryParse(idElement.GetString(), out var id) || id == Guid.Empty
            || !user.TryGetProperty("email", out var emailElement) || emailElement.ValueKind != JsonValueKind.String
            || string.IsNullOrEmpty(emailElement.GetString())) throw Unavailable();
        var email = emailElement.GetString()!;
        var displayName = email.Split('@')[0];
        if (user.TryGetProperty("user_metadata", out var data) && data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("display_name", out var name) && name.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(name.GetString())) displayName = name.GetString()!;
        var confirmed = user.TryGetProperty("email_confirmed_at", out var confirmedAt) && confirmedAt.ValueKind == JsonValueKind.String
            && confirmedAt.TryGetDateTimeOffset(out _);
        try
        {
            var isAdmin = user.TryGetProperty("app_metadata", out var applicationData) && applicationData.ValueKind == JsonValueKind.Object
                && applicationData.TryGetProperty("role", out var role) && role.ValueKind == JsonValueKind.String && role.GetString() == "admin";
            var mfaEnabled = false;
            if (user.TryGetProperty("factors", out var factors) && factors.ValueKind != JsonValueKind.Null)
            {
                if (factors.ValueKind != JsonValueKind.Array) throw Unavailable();
                foreach (var factor in factors.EnumerateArray())
                {
                    if (factor.ValueKind != JsonValueKind.Object || !factor.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String) throw Unavailable();
                    if (status.GetString() == "verified") mfaEnabled = true;
                }
            }
            return new UserProfile(id, EmailAddress.Create(email), displayName, confirmed, isAdmin, mfaEnabled, HasSecondFactor(validatedToken, id));
        }
        catch (DomainValidationException)
        {
            // Invalid upstream data is not a validation error in the caller's request.
            throw Unavailable();
        }
    }

    // Only called after Supabase has validated this exact bearer token (or issued it in a trusted response).
    private static bool HasSecondFactor(string? token, Guid owner)
    {
        try
        {
            var part = token?.Split('.')[1].Replace('-', '+').Replace('_', '/'); if (part is null) return false;
            part = part.PadRight((part.Length + 3) / 4 * 4, '=');
            using var payload = JsonDocument.Parse(Convert.FromBase64String(part));
            return payload.RootElement.TryGetProperty("sub", out var sub) && Guid.TryParse(sub.GetString(), out var id) && id == owner
                && payload.RootElement.TryGetProperty("aal", out var aal) && aal.GetString() == "aal2";
        }
        catch (Exception e) when (e is FormatException or JsonException or IndexOutOfRangeException or InvalidOperationException) { return false; }
    }
    public static AuthSession ReadSession(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("access_token", out var access) || access.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(access.GetString())
            || !data.TryGetProperty("refresh_token", out var refresh) || refresh.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(refresh.GetString())
            || !data.TryGetProperty("expires_in", out var expiry) || expiry.ValueKind != JsonValueKind.Number || !expiry.TryGetInt64(out var expiresIn) || expiresIn <= 0
            || !data.TryGetProperty("user", out var user)) throw Unavailable();
        var profile = ReadUser(user, access.GetString());
        return new AuthSession(access.GetString()!, refresh.GetString()!, expiresIn,
            new ProfileResponse(profile.Id, profile.Email.Value, profile.DisplayName, profile.EmailConfirmed, profile.IsAdmin, profile.MfaEnabled, profile.MfaVerified));
    }

    private static ApplicationFailureException MapError(HttpStatusCode status, string code) => code switch
    {
        "email_not_confirmed"  => new(FailureKind.Forbidden, "auth.email_not_confirmed",  "Confirm your email before signing in."),
        "phone_not_confirmed"  => new(FailureKind.Forbidden, "auth.phone_not_confirmed",  "Confirm your phone before signing in."),
        "otp_disabled"         => new(FailureKind.Unavailable, "auth.phone_disabled", "Phone sign-in is not enabled."),
        "invalid_credentials" or "refresh_token_not_found" or "refresh_token_already_used" or "session_not_found" or "bad_jwt" =>
            new(FailureKind.Unauthorized, "auth.invalid_credentials", "Credentials or session are invalid. Sign in again."),
        "user_already_exists" or "email_exists" => new(FailureKind.Conflict, "auth.registration_failed", "Registration could not be completed."),
        "reauthentication_needed" or "reauthentication_not_valid" => new(FailureKind.Forbidden, "auth.reauthentication_required", "Sign in again before changing your password."),
        _ when (int)status >= 500 => Unavailable(),
        _ when status == HttpStatusCode.TooManyRequests => new(FailureKind.RateLimited, "auth.rate_limited", "Too many attempts. Try again later."),
        _ when status == HttpStatusCode.Unauthorized => new(FailureKind.Unauthorized, "auth.invalid_session", "Session is invalid. Sign in again."),
        _ when status == HttpStatusCode.Forbidden => new(FailureKind.Forbidden, "auth.forbidden", "This action is not allowed."),
        _ => new(FailureKind.InvalidRequest, "auth.request_rejected", "The authentication request was rejected. Check the input or request a new email link.")
    };

    internal static ApplicationFailureException Unavailable() => new(FailureKind.Unavailable, "auth.provider_unavailable", "Authentication service is unavailable. Try again later.");
}
