using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Flenta.Application.Features.Auth;
using Flenta.Infrastructure.Configuration;
using Microsoft.Extensions.Options;
using Flenta.Application.Abstractions;
using System.Net.Http.Json;

namespace Flenta.Infrastructure.Authentication;

internal sealed record DirectoryUser(Guid Id, string DisplayName, string? Email, bool EmailConfirmed, DateTimeOffset CreatedAt);
internal sealed record DirectoryPage(IReadOnlyList<DirectoryUser> Users, int Total);

internal sealed class SupabaseAdminDirectory(HttpClient client, IOptions<SupabaseOptions> supabase, IOptions<AdminOptions> admin)
    : ISupabasePasswordReset
{
    public async Task<DirectoryPage> ListAsync(int page, int pageSize, string email, CancellationToken ct)
    {
        var path = $"users?page={page}&per_page={pageSize}";
        if (email.Length > 0) path += "&filter=" + Uri.EscapeDataString(email.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_"));
        var (json, total) = await SendAsync(path, ct);
        using (json)
        {
            if (json is null || total is null || json.RootElement.ValueKind != JsonValueKind.Object
                || !json.RootElement.TryGetProperty("users", out var users) || users.ValueKind != JsonValueKind.Array
                || users.GetArrayLength() > pageSize || users.GetArrayLength() > total.Value) throw Unavailable();
            return new DirectoryPage(users.EnumerateArray().Select(ReadUser).ToArray(), total.Value);
        }
    }

    public async Task SetPasswordAsync(
    Guid userId,
    string newPassword,
    CancellationToken cancellationToken)
    {
    if (!supabase.Value.Enabled ||
        string.IsNullOrWhiteSpace(admin.Value.SupabaseSecretKey))
    {
        throw Unavailable();
    }

    using var request = new HttpRequestMessage(
        HttpMethod.Put,
        $"{supabase.Value.Url.TrimEnd('/')}/auth/v1/admin/users/{userId:D}");

    request.Headers.Add("apikey", admin.Value.SupabaseSecretKey);

    if (!admin.Value.SupabaseSecretKey.StartsWith(
            "sb_secret_", StringComparison.Ordinal))
    {
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            admin.Value.SupabaseSecretKey);
    }

    request.Content = JsonContent.Create(new { password = newPassword });

    try
    {
        using var response = await client.SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new ApplicationFailureException(
                FailureKind.RateLimited,
                "admin.rate_limited",
                "The password reset service is busy. Try again later.");
        }

        if (!response.IsSuccessStatusCode)
            throw Unavailable();
    }
    catch (Exception failure) when (
        failure is HttpRequestException or IOException ||
        failure is OperationCanceledException &&
        !cancellationToken.IsCancellationRequested)
    {
        throw Unavailable();
    }
    }

    public async Task<IReadOnlyList<DirectoryUser>> AllAsync(CancellationToken ct)
    {
        var first = await ListAsync(1, 1000, "", ct);
        // Bound administrative snapshots; never return a truncated count as a complete result.
        if (first.Total > 100000) throw Unavailable();
        var users = new List<DirectoryUser>(first.Users);
        for (var page = 2; (page - 1L) * 1000 < first.Total; page++)
        {
            var next = await ListAsync(page, 1000, "", ct);
            if (next.Total != first.Total) throw Unavailable();
            users.AddRange(next.Users);
        }
        if (users.Select(u => u.Id).Distinct().Count() != first.Total) throw Unavailable();
        return users;
    }

    public async Task SetLoginBlockAsync(Guid owner, bool blocked, CancellationToken ct)
    {
        var (json, _) = await SendAsync($"users/{owner:D}", ct, blocked);
        using (json)
        {
            var user = json.RootElement;
            if (user.ValueKind != JsonValueKind.Object || !user.TryGetProperty("id", out var id) ||
                id.ValueKind != JsonValueKind.String || !id.TryGetGuid(out var actual) || actual != owner)
                throw Unavailable();
            var banned = user.TryGetProperty("banned_until", out var until) && until.ValueKind == JsonValueKind.String
                && until.TryGetDateTimeOffset(out var time) && time > DateTimeOffset.UtcNow;
            if (blocked != banned) throw Unavailable();
        }
    }

    private async Task<(JsonDocument Json, int? Total)> SendAsync(string path, CancellationToken ct, bool? blocked = null)
    {
        if (!supabase.Value.Enabled || string.IsNullOrWhiteSpace(admin.Value.SupabaseSecretKey))
            throw new ApplicationFailureException(FailureKind.Unavailable, "admin.directory_not_configured", "The client directory is unavailable. Contact the administrator.");
        using var request = new HttpRequestMessage(blocked.HasValue ? HttpMethod.Put : HttpMethod.Get, supabase.Value.Url.TrimEnd('/') + "/auth/v1/admin/" + path);
        // The local account restriction is indefinite. GoTrue requires a duration or "none".
        if (blocked.HasValue) request.Content = System.Net.Http.Json.JsonContent.Create(new { ban_duration = blocked.Value ? "876000h" : "none" });
        request.Headers.Add("apikey", admin.Value.SupabaseSecretKey);
        if (!admin.Value.SupabaseSecretKey.StartsWith("sb_secret_", StringComparison.Ordinal))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin.Value.SupabaseSecretKey);
        try
        {
            using var response = await client.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new ApplicationFailureException(FailureKind.RateLimited, "admin.rate_limited", "The client directory is busy. Try again later.");
            if (!response.IsSuccessStatusCode) throw Unavailable();
            int? total = null;
            if (response.Headers.TryGetValues("x-total-count", out var values)
                && int.TryParse(values.SingleOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count >= 0) total = count;
            var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return (json, total);
        }
        catch (Exception failure) when (failure is HttpRequestException or IOException or JsonException or InvalidOperationException
            || failure is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw Unavailable();
        }
    }

    private static DirectoryUser ReadUser(JsonElement user)
    {
        if (user.ValueKind != JsonValueKind.Object || !user.TryGetProperty("id", out var idValue)
            || idValue.ValueKind != JsonValueKind.String || !Guid.TryParse(idValue.GetString(), out var id) || id == Guid.Empty
            || !user.TryGetProperty("created_at", out var created) || created.ValueKind != JsonValueKind.String
            || !created.TryGetDateTimeOffset(out var createdAt)) throw Unavailable();
        var email = user.TryGetProperty("email", out var emailValue) && emailValue.ValueKind == JsonValueKind.String ? emailValue.GetString() : null;
        if (email?.Length > 254 || email?.Any(char.IsControl) == true) throw Unavailable();
        var name = email ?? id.ToString("D");
        if (user.TryGetProperty("user_metadata", out var data) && data.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in new[] { "display_name", "full_name", "name" })
                if (data.TryGetProperty(property, out var text) && text.ValueKind == JsonValueKind.String
                    && text.GetString()?.Trim() is { Length: > 0 and <= 100 } candidate && !candidate.Any(char.IsControl))
                { name = candidate; break; }
        }
        var confirmed = user.TryGetProperty("email_confirmed_at", out var confirmedAt) && confirmedAt.ValueKind == JsonValueKind.String
            && confirmedAt.TryGetDateTimeOffset(out _);
        return new DirectoryUser(id, name, email, confirmed, createdAt);
    }

    private static ApplicationFailureException Unavailable() =>
        new(FailureKind.Unavailable, "admin.directory_unavailable", "Client information is temporarily unavailable. Try again later.");

    public async Task<Guid> CreateUserAsync(string email, string password, string displayName,
        string fullName, DateOnly dateOfBirth, string? contactPhone, string taxNumber, CancellationToken ct)
    {
        if (!supabase.Value.Enabled || string.IsNullOrWhiteSpace(admin.Value.SupabaseSecretKey))
            throw Unavailable();

        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{supabase.Value.Url.TrimEnd('/')}/auth/v1/admin/users");
        request.Headers.Add("apikey", admin.Value.SupabaseSecretKey);
        if (!admin.Value.SupabaseSecretKey.StartsWith("sb_secret_", StringComparison.Ordinal))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin.Value.SupabaseSecretKey);

        var payload = new Dictionary<string, object?>
        {
            ["email"] = email,
            ["password"] = password,
            ["email_confirm"] = true,
            ["user_metadata"] = new
            {
                display_name = displayName,
                full_name = fullName,
                date_of_birth = dateOfBirth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                contact_phone = contactPhone,
                tax_number = taxNumber,
            },
        };

        if (!string.IsNullOrWhiteSpace(contactPhone))
        {
            payload["phone"] = contactPhone;
            payload["phone_confirm"] = true;
        }

        request.Content = JsonContent.Create(payload);

        try
        {
            using var response = await client.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new ApplicationFailureException(FailureKind.RateLimited, "admin.rate_limited", "The registration service is busy. Try again later.");

            if (response.StatusCode == HttpStatusCode.UnprocessableEntity)
            {
                string? errorCode = null;
                try
                {
                    var body = await response.Content.ReadAsStringAsync(ct);
                    if (!string.IsNullOrEmpty(body))
                    {
                        using var err = JsonDocument.Parse(body);
                        if (err.RootElement.ValueKind == JsonValueKind.Object
                            && err.RootElement.TryGetProperty("error_code", out var ec)
                            && ec.ValueKind == JsonValueKind.String)
                        {
                            errorCode = ec.GetString();
                        }
                    }
                }
                catch (JsonException) { }

                if (errorCode is "email_exists" or "user_already_exists")
                    throw new EmailAlreadyExistsException();

                throw new ApplicationFailureException(FailureKind.Conflict, "auth.registration_failed", "Registration could not be completed.");
            }

            if (!response.IsSuccessStatusCode) throw Unavailable();

            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            if (json.RootElement.ValueKind != JsonValueKind.Object
                || !json.RootElement.TryGetProperty("id", out var idEl)
                || idEl.ValueKind != JsonValueKind.String
                || !Guid.TryParse(idEl.GetString(), out var id) || id == Guid.Empty)
                throw Unavailable();
            return id;
        }
        catch (Exception failure) when (failure is HttpRequestException or IOException or JsonException
            || failure is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw Unavailable();
        }
    }

    public async Task<AuthSession> CreateSessionAsync(Guid userId, CancellationToken ct)
    {
        if (!supabase.Value.Enabled || string.IsNullOrWhiteSpace(admin.Value.SupabaseSecretKey))
            throw Unavailable();

        using var userRequest = new HttpRequestMessage(HttpMethod.Get,
            $"{supabase.Value.Url.TrimEnd('/')}/auth/v1/admin/users/{userId:D}");
        AddAdminHeaders(userRequest);

        string? email;
        try
        {
            using var userResponse = await client.SendAsync(userRequest, ct);
            if (!userResponse.IsSuccessStatusCode) throw Unavailable();
            using var userJson = await JsonDocument.ParseAsync(
                await userResponse.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            email = userJson.RootElement.TryGetProperty("email", out var emailEl)
                && emailEl.ValueKind == JsonValueKind.String ? emailEl.GetString() : null;
        }
        catch (Exception failure) when (failure is HttpRequestException or IOException or JsonException
            || failure is OperationCanceledException && !ct.IsCancellationRequested)
        { throw Unavailable(); }
        if (string.IsNullOrWhiteSpace(email)) throw Unavailable();

        using var linkRequest = new HttpRequestMessage(HttpMethod.Post,
            $"{supabase.Value.Url.TrimEnd('/')}/auth/v1/admin/generate_link");
        AddAdminHeaders(linkRequest);
        linkRequest.Content = JsonContent.Create(new { type = "magiclink", email });

        string emailOtp;
        try
        {
            using var linkResponse = await client.SendAsync(linkRequest, ct);
            if (!linkResponse.IsSuccessStatusCode) throw Unavailable();
            using var linkJson = await JsonDocument.ParseAsync(
                await linkResponse.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            if (!linkJson.RootElement.TryGetProperty("email_otp", out var otpEl)
                || otpEl.ValueKind != JsonValueKind.String) throw Unavailable();
            emailOtp = otpEl.GetString() ?? throw Unavailable();
        }
        catch (Exception failure) when (failure is HttpRequestException or IOException or JsonException
            || failure is OperationCanceledException && !ct.IsCancellationRequested)
        { throw Unavailable(); }

        using var verifyRequest = new HttpRequestMessage(HttpMethod.Post,
            $"{supabase.Value.Url.TrimEnd('/')}/auth/v1/verify");
        verifyRequest.Headers.Add("apikey", supabase.Value.PublishableKey);
        verifyRequest.Content = JsonContent.Create(new { email, token = emailOtp, type = "magiclink" });

        try
        {
            using var verifyResponse = await client.SendAsync(verifyRequest, ct);
            if (!verifyResponse.IsSuccessStatusCode) throw Unavailable();
            using var verifyJson = await JsonDocument.ParseAsync(
                await verifyResponse.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return SupabaseAuthClient.ReadSession(verifyJson.RootElement);
        }
        catch (Exception failure) when (failure is HttpRequestException or IOException or JsonException
            || failure is OperationCanceledException && !ct.IsCancellationRequested)
        { throw Unavailable(); }
    }

    private void AddAdminHeaders(HttpRequestMessage request)
    {
        request.Headers.Add("apikey", admin.Value.SupabaseSecretKey);
        if (!admin.Value.SupabaseSecretKey.StartsWith("sb_secret_", StringComparison.Ordinal))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin.Value.SupabaseSecretKey);
    }

    public async Task<string?> GetEmailAsync(Guid userId, CancellationToken ct)
    {
        if (!supabase.Value.Enabled || string.IsNullOrWhiteSpace(admin.Value.SupabaseSecretKey))
            throw Unavailable();

        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"{supabase.Value.Url.TrimEnd('/')}/auth/v1/admin/users/{userId:D}");
        AddAdminHeaders(request);

        try
        {
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) throw Unavailable();

            using var json = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);

            return json.RootElement.TryGetProperty("email", out var emailEl)
                && emailEl.ValueKind == JsonValueKind.String
                ? emailEl.GetString()
                : null;
        }
        catch (Exception failure) when (
            failure is HttpRequestException or IOException or JsonException ||
            failure is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw Unavailable();
        }
    }
}