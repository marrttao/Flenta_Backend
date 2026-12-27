using System.Globalization;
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
            || !Guid.TryParse(idElement.GetString(), out var id) || id == Guid.Empty) throw Unavailable();
        var email = user.TryGetProperty("email", out var address) && address.ValueKind == JsonValueKind.String ? address.GetString() : null;
        var phone = user.TryGetProperty("phone", out var number) && number.ValueKind == JsonValueKind.String
            ? PhoneNumber.Normalize(number.GetString(), provider: true) : null;
        if (string.IsNullOrEmpty(email) && phone == null) throw Unavailable();
        var phoneConfirmed = user.TryGetProperty("phone_confirmed_at", out var phoneTime)
            && phoneTime.ValueKind == JsonValueKind.String && phoneTime.TryGetDateTimeOffset(out _);
        var displayName = string.IsNullOrEmpty(email) ? phone! : email.Split('@')[0];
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
            var contact = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("contact_phone", out var field)
                && field.ValueKind == JsonValueKind.String ? PhoneNumber.Normalize(field.GetString()) : null;

            string? fullName = null;
            DateOnly? dateOfBirth = null;
            if (data.ValueKind == JsonValueKind.Object)
            {
                if (data.TryGetProperty("full_name", out var fn) && fn.ValueKind == JsonValueKind.String
                    && fn.GetString()?.Trim() is { Length: > 0 and <= 100 } nameText && !nameText.Any(char.IsControl))
                    fullName = nameText;
                if (data.TryGetProperty("date_of_birth", out var dob) && dob.ValueKind == JsonValueKind.String
                    && DateOnly.TryParseExact(dob.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var parsedDob))
                    dateOfBirth = parsedDob;
            }

            var assurance = ReadAssurance(validatedToken, id);
            return new UserProfile(id, string.IsNullOrEmpty(email) ? null : EmailAddress.Create(email), displayName, confirmed,
                isAdmin, mfaEnabled, assurance.SecondFactor, phone, phoneConfirmed, contact,
                fullName, dateOfBirth, assurance.OneTimeCodeAt);
        }
        catch (DomainValidationException)
        {
            // Invalid upstream data is not a validation error in the caller's request.
            throw Unavailable();
        }
    }

    // Only called after Supabase has validated this exact bearer token (or issued it in a trusted response).
    private static (bool SecondFactor, DateTimeOffset? OneTimeCodeAt) ReadAssurance(string? token, Guid owner)
    {
        try
        {
            var part = token?.Split('.')[1].Replace('-', '+').Replace('_', '/'); if (part is null) return default;
            part = part.PadRight((part.Length + 3) / 4 * 4, '=');
            using var payload = JsonDocument.Parse(Convert.FromBase64String(part));
            var root = payload.RootElement;
            if (!root.TryGetProperty("sub", out var sub) || !Guid.TryParse(sub.GetString(), out var id) || id != owner) return default;
            var secondFactor = root.TryGetProperty("aal", out var aal) && aal.GetString() == "aal2";
            DateTimeOffset? code = null;
            if (root.TryGetProperty("amr", out var methods) && methods.ValueKind == JsonValueKind.Array)
                foreach (var entry in methods.EnumerateArray())
                    if (entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("method", out var method)
                        && method.GetString() is "otp" or "recovery" or "magiclink"
                        && entry.TryGetProperty("timestamp", out var time) && time.TryGetInt64(out var seconds)
                        && seconds is > 0 and < 253402300800 && (code is null || seconds > code.Value.ToUnixTimeSeconds()))
                        code = DateTimeOffset.FromUnixTimeSeconds(seconds);
            return (secondFactor, code);
        }
        catch (Exception e) when (e is FormatException or JsonException or IndexOutOfRangeException or InvalidOperationException) { return default; }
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
            Flenta.Application.Features.Profile.ProfileService.ToResponse(profile));
    }

    private static ApplicationFailureException MapError(HttpStatusCode status, string code) => code switch
    {
        "otp_expired" or "otp_disabled" => new(FailureKind.InvalidRequest, "auth.invalid_code", "Code invalid or expired."),
        "mfa_verification_failed" or "mfa_challenge_expired" => new(FailureKind.InvalidRequest, "auth.invalid_mfa_code", "Incorrect or expired authenticator code."),
        "mfa_totp_enroll_not_enabled" or "mfa_totp_verify_not_enabled" => new(FailureKind.Unavailable, "auth.mfa_unavailable", "Authenticator setup is turned off."),
        "too_many_enrolled_mfa_factors" => new(FailureKind.Conflict, "auth.mfa_limit", "Too many authenticators. Remove an unused one first."),
        "phone_not_confirmed" => new(FailureKind.Forbidden, "auth.phone_not_confirmed", "Confirm your phone first."),
        "phone_exists" => new(FailureKind.Conflict, "auth.registration_failed", "Registration could not be completed."),
        "signup_disabled" => new(FailureKind.InvalidRequest, "auth.registration_disabled", "Registration unavailable."),
        "user_not_found" => new(FailureKind.NotFound, "auth.user_not_found", "Account not found."),
        "email_not_confirmed" => new(FailureKind.Forbidden, "auth.email_not_confirmed", "Confirm your email before signing in."),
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