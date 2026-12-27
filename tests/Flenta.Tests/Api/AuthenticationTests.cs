using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Flenta.Application.Features.Auth;
using Flenta.Infrastructure.Configuration;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Flenta.Application.Abstractions.Kyc;
using Flenta.Tests.Kyc;

namespace Flenta.Tests.Api;

public sealed class AuthenticationTests
{
    [Fact]
    public async Task Profile_and_password_changes_require_authentication()
    {
        using var host = CreateHost(new ProviderHandler());
        using var client = host.CreateClient();
        using var profile = await client.GetAsync("/api/profile");
        using var password = await client.PutAsJsonAsync("/api/auth/password", new { newPassword = "a-valid-long-password" });
        Assert.Equal(HttpStatusCode.Unauthorized, profile.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, password.StatusCode);
    }

    [Fact]
    public async Task Registration_validates_input_before_contacting_the_provider()
    {
        var provider = new ProviderHandler();
        using var host = CreateHost(provider);
        using var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/register", new { email = "test@example.com", password = "short", displayName = "Test", codeChallenge = new string('a', 43) });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(provider.Requests);
    }

    [Fact]
    public async Task Signup_uses_PKCE_and_does_not_return_a_session_before_email_confirmation()
    {
        var provider = new ProviderHandler();
        using var host = CreateHost(provider);
        using var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/register", new { email = "test@example.com", password = "a-valid-long-password", displayName = "Test", codeChallenge = new string('a', 43) });
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<RegistrationResult>();
        Assert.NotNull(result);
        Assert.True(result.RequiresEmailConfirmation);
        Assert.Null(result.Session);
        var request = Assert.Single(provider.Requests);
        Assert.Contains("redirect_to=", request.Path);
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal("s256", body.RootElement.GetProperty("code_challenge_method").GetString());
        Assert.Equal("Test", body.RootElement.GetProperty("data").GetProperty("display_name").GetString());
    }

    [Fact]
    public async Task Login_profile_update_password_and_logout_use_the_validated_user_session()
    {
        var provider = new ProviderHandler();
        using var host = CreateHost(provider);
        using var client = host.CreateClient();
        using var login = await client.PostAsJsonAsync("/api/auth/login", new { email = "test@example.com", password = "a-valid-long-password" });
        login.EnsureSuccessStatusCode();
        Assert.Equal("no-store", login.Headers.CacheControl?.ToString());
        var session = await login.Content.ReadFromJsonAsync<AuthSession>();
        Assert.NotNull(session);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        var profile = await client.GetFromJsonAsync<ProfileResponse>("/api/profile");
        Assert.Equal(ProviderHandler.UserId, profile?.Id);
        using var update = await client.PutAsJsonAsync("/api/profile", new { displayName = "New Name", userId = Guid.NewGuid() });
        update.EnsureSuccessStatusCode();
        var updated = await update.Content.ReadFromJsonAsync<ProfileResponse>();
        Assert.Equal("New Name", updated?.DisplayName);
        Assert.Equal(ProviderHandler.UserId, updated?.Id);
        using var unconfirmed = await client.PutAsJsonAsync("/api/auth/password", new { newPassword = "new-valid-password" });
        Assert.Equal(HttpStatusCode.BadRequest, unconfirmed.StatusCode);
        Assert.Contains("auth.current_password_required", await unconfirmed.Content.ReadAsStringAsync());
        using var password = await client.PutAsJsonAsync("/api/auth/password", new { newPassword = "new-valid-password", currentPassword = "a-valid-long-password" });
        Assert.Equal(HttpStatusCode.NoContent, password.StatusCode);
        using var logout = await client.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Contains(provider.Requests, r => r.Path.EndsWith("logout?scope=local", StringComparison.Ordinal) && r.Token == "access-fixture");
    }

    [Fact]
    public async Task Refresh_and_PKCE_exchange_forward_the_expected_grants()
    {
        var provider = new ProviderHandler();
        using var host = CreateHost(provider);
        using var client = host.CreateClient();
        using var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = "refresh-fixture" });
        refresh.EnsureSuccessStatusCode();
        var session = await refresh.Content.ReadFromJsonAsync<AuthSession>();
        Assert.Equal("rotated-refresh-fixture", session?.RefreshToken);
        using var exchange = await client.PostAsJsonAsync("/api/auth/exchange", new { code = "one-time-code", codeVerifier = new string('b', 43) });
        exchange.EnsureSuccessStatusCode();
        Assert.Contains(provider.Requests, r => r.Path.EndsWith("grant_type=pkce", StringComparison.Ordinal) && r.Body.Contains("code_verifier", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Recovery_sends_OTP_and_returns_a_generic_non_enumerating_response()
    {
    var provider = new ProviderHandler();
    using var host = CreateHost(provider);
    using var client = host.CreateClient();

    using var response = await client.PostAsJsonAsync(
        "/api/auth/recover",
        new { email = "unknown@example.com" });

    Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    Assert.Contains(
        "If the address is registered",
        await response.Content.ReadAsStringAsync());

    var request = Assert.Single(provider.Requests);
    Assert.EndsWith("/recover", request.Path);

    using var body = JsonDocument.Parse(request.Body);
    Assert.Equal(
        "unknown@example.com",
        body.RootElement.GetProperty("email").GetString());
    Assert.False(body.RootElement.TryGetProperty("code_challenge", out _));
    }

    [Fact]
    public async Task Recovery_verification_sends_the_email_code_to_supabase_and_returns_a_session()
    {
    var provider = new ProviderHandler();
    using var host = CreateHost(provider);
    using var client = host.CreateClient();

    using var response = await client.PostAsJsonAsync(
        "/api/auth/verify-recovery",
        new { email = "test@example.com", code = "123456" });

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);

    var session = await response.Content.ReadFromJsonAsync<AuthSession>();
    Assert.NotNull(session);
    Assert.Equal("access-fixture", session.AccessToken);

    var request = Assert.Single(provider.Requests);
    Assert.EndsWith("/verify", request.Path);

    using var body = JsonDocument.Parse(request.Body);
    Assert.Equal("test@example.com", body.RootElement.GetProperty("email").GetString());
    Assert.Equal("123456", body.RootElement.GetProperty("token").GetString());
    Assert.Equal("recovery", body.RootElement.GetProperty("type").GetString());
    }

    [Fact]
    public async Task Recovery_verification_rejects_invalid_code_before_contacting_the_provider()
    {
    var provider = new ProviderHandler();
    using var host = CreateHost(provider);
    using var client = host.CreateClient();

    using var response = await client.PostAsJsonAsync(
        "/api/auth/verify-recovery",
        new { email = "test@example.com", code = "12a456" });

    Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    Assert.Empty(provider.Requests);
    }

    [Fact]
    public async Task Invalid_tokens_are_rejected_without_trusting_their_claims()
    {
        using var host = CreateHost(new ProviderHandler());
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "forged-token");
        using var response = await client.GetAsync("/api/profile");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Provider_network_errors_return_503_without_internal_details()
    {
        using var host = CreateHost(new ProviderHandler { Offline = true });
        using var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/login", new { email = "test@example.com", password = "a-valid-long-password" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.DoesNotContain("private-provider-error", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"access_token\":123}")]
    [InlineData("{\"access_token\":\"access\",\"refresh_token\":false}")]
    [InlineData("{\"access_token\":\"access\",\"refresh_token\":\"refresh\",\"expires_in\":\"3600\"}")]
    [InlineData("{\"access_token\":\"access\",\"refresh_token\":\"refresh\",\"expires_in\":3600,\"user\":null}")]
    public async Task Malformed_provider_sessions_are_reported_as_unavailable(string content)
    {
        using var host = CreateHost(new ProviderHandler { ResponseContent = content });
        using var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/login", new { email = "test@example.com", password = "a-valid-long-password" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("auth.provider_unavailable", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{\"id\":123,\"email\":\"test@example.com\"}")]
    [InlineData("{\"id\":\"61b067c6-20e4-48bb-bfa6-bbecedbaeb99\",\"email\":123}")]
    [InlineData("{\"id\":\"61b067c6-20e4-48bb-bfa6-bbecedbaeb99\",\"email\":\"invalid-email\"}")]
    [InlineData("{\"id\":\"61b067c6-20e4-48bb-bfa6-bbecedbaeb99\",\"email\":\"test@example.com\",\"user_metadata\":{\"display_name\":\"invalid\\nname\"}}")]
    public async Task Malformed_provider_profiles_are_not_reported_as_client_input_errors(string content)
    {
        using var host = CreateHost(new ProviderHandler { ResponseContent = content });
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "access-fixture");
        using var response = await client.GetAsync("/api/profile");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("auth.provider_unavailable", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"error_code\":123}")]
    public async Task Malformed_provider_errors_preserve_the_http_failure_category(string content)
    {
        using var host = CreateHost(new ProviderHandler { ResponseContent = content, ResponseStatus = HttpStatusCode.TooManyRequests });
        using var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = "refresh-fixture" });
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Contains("auth.rate_limited", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    public async Task Malformed_signup_responses_cannot_report_a_successful_registration(string content)
    {
        using var host = CreateHost(new ProviderHandler { ResponseContent = content });
        using var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/register", new { email = "test@example.com", password = "a-valid-long-password", displayName = "Test", codeChallenge = new string('a', 43) });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Authentication_attempts_are_rate_limited()
    {
        using var host = CreateHost(new ProviderHandler());
        using var client = host.CreateClient();
        for (var i = 0; i < 10; i++)
        {
            using var response = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = "fixture" });
            response.EnsureSuccessStatusCode();
        }
        using var rejected = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = "fixture" });
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
    }

    private static WebApplicationFactory<Program> CreateHost(ProviderHandler provider) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<IKycAccessPolicy, ApprovedKycPolicy>();
            services.Configure<SupabaseOptions>(options =>
            {
                options.Enabled = true;
                options.Url = "http://127.0.0.1:9999";
                options.PublishableKey = "sb_publishable_test_fixture";
            });
            services.AddHttpClient("SupabaseAuthClient").ConfigurePrimaryHttpMessageHandler(() => provider);
        }));

    [Fact]
    public async Task PKCE_verifiers_with_a_trailing_newline_are_rejected_before_contacting_the_provider()
    {
        var provider = new ProviderHandler();
        using var host = CreateHost(provider);
        using var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/exchange",
            new { code = "one-time-code", codeVerifier = new string('b', 43) + "\n" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(provider.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("{\"access_token\":42}")]
    [InlineData("{\"access_token\":\"a\",\"refresh_token\":false}")]
    [InlineData("{\"access_token\":\"a\",\"refresh_token\":\"r\",\"expires_in\":\"3600\",\"user\":{}}")]
    [InlineData("{\"access_token\":\"a\",\"refresh_token\":\"r\",\"expires_in\":3600,\"user\":[]}")]
    [InlineData("{\"access_token\":\"a\",\"refresh_token\":\"r\",\"expires_in\":3600,\"user\":{\"id\":42}}")]
    public async Task Malformed_provider_sessions_return_a_safe_503(string body)
    {
        using var host = CreateHost(new ProviderHandler { ResponseBody = body });
        using var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "test@example.com", password = "a-valid-long-password" });
        await AssertProviderUnavailable(response);
    }

    [Theory]
    [InlineData("{\"id\":\"61b067c6-20e4-48bb-bfa6-bbecedbaeb99\",\"email\":42}")]
    [InlineData("{\"id\":\"61b067c6-20e4-48bb-bfa6-bbecedbaeb99\",\"email\":\"invalid-address\"}")]
    [InlineData("{\"id\":\"61b067c6-20e4-48bb-bfa6-bbecedbaeb99\",\"email\":\"test@example.com\",\"user_metadata\":{\"display_name\":\"bad\\nname\"}}")]
    public async Task Malformed_provider_profiles_are_not_reported_as_client_validation_errors(string body)
    {
        using var host = CreateHost(new ProviderHandler { ResponseBody = body });
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "access-fixture");
        using var response = await client.GetAsync("/api/profile");
        await AssertProviderUnavailable(response);
    }

    [Theory]
    [InlineData("[]", HttpStatusCode.Unauthorized)]
    [InlineData("null", HttpStatusCode.Forbidden)]
    [InlineData("{\"error_code\":42}", HttpStatusCode.TooManyRequests)]
    [InlineData("not-json", HttpStatusCode.ServiceUnavailable)]
    public async Task Malformed_provider_errors_preserve_the_HTTP_status_mapping(string body, HttpStatusCode status)
    {
        using var host = CreateHost(new ProviderHandler { ResponseBody = body, ResponseStatus = status });
        using var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "test@example.com", password = "a-valid-long-password" });
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Empty_signup_response_is_not_reported_as_successful_registration()
    {
        using var host = CreateHost(new ProviderHandler { ResponseBody = "" });
        using var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email = "test@example.com", password = "a-valid-long-password",
            displayName = "Test", codeChallenge = new string('a', 43)
        });
        await AssertProviderUnavailable(response);
    }

    private static async Task AssertProviderUnavailable(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("auth.provider_unavailable", document.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task Phone_registration_and_recovery_use_sms_without_creating_accounts_on_recovery()
    {
        var phone = "+380501234567";
        var provider = new ProviderHandler { ResponseBody = JsonSerializer.Serialize(new { id = ProviderHandler.UserId, phone }) };
        using var host = CreateHost(provider);
        using var client = host.CreateClient();
        var registration = await client.PostAsJsonAsync("/api/auth/phone/register", new { phone, password = "test-password-long", displayName = "Test" });
        Assert.Equal(HttpStatusCode.Accepted, registration.StatusCode);
        Assert.EndsWith("/signup", provider.Requests[0].Path);
        var recovery = await client.PostAsJsonAsync("/api/auth/phone/recover", new { phone });
        Assert.Equal(HttpStatusCode.Accepted, recovery.StatusCode);
        Assert.EndsWith("/otp", provider.Requests[1].Path);
        Assert.Contains("\"create_user\":false", provider.Requests[1].Body);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/phone/verify", new { phone, code = "123" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/phone/recover", new { phone = "abc" })).StatusCode);
        Assert.Equal(2, provider.Requests.Count);
    }

    [Theory]
    [InlineData("login", "380501234567", true, HttpStatusCode.OK)]
    [InlineData("verify", "380501234567", true, HttpStatusCode.OK)]
    [InlineData("verify", "380501234568", true, HttpStatusCode.Forbidden)]
    [InlineData("login", "380501234567", false, HttpStatusCode.Forbidden)]
    public async Task Phone_sessions_require_the_matching_verified_number(string route, string number, bool confirmed, HttpStatusCode expected)
    {
        var user = new { id = ProviderHandler.UserId, phone = number, phone_confirmed_at = confirmed ? "2026-01-01T00:00:00Z" : null };
        var provider = new ProviderHandler { ResponseBody = JsonSerializer.Serialize(new { user, access_token = "access", refresh_token = "refresh", expires_in = 3600 }) };
        using var host = CreateHost(provider);
        using var client = host.CreateClient();
        var result = await client.PostAsJsonAsync("/api/auth/phone/" + route, new { phone = "+380501234567", password = "long-password", code = "123456" });
        Assert.Equal(expected, result.StatusCode);
        Assert.Contains("\"phone\":\"+380501234567\"", Assert.Single(provider.Requests).Body.Replace("\\u002B", "+"));
        if (expected != HttpStatusCode.OK) Assert.DoesNotContain("refreshToken", await result.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Phone_change_is_authenticated_and_checks_the_new_verified_number()
    {
        var provider = new ProviderHandler { ResponseBody = JsonSerializer.Serialize(new {
            id = ProviderHandler.UserId, phone = "380501234567", phone_confirmed_at = "2026-01-01T00:00:00Z" }) };
        using var host = CreateHost(provider);
        using var client = host.CreateClient();
        const string route = "/api/auth/phone/change";
        var data = new { phone = "+380501234567", code = "123456" };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(route, data)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "session");
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync(route, data)).StatusCode);
        (await client.PostAsJsonAsync(route + "/verify", data)).EnsureSuccessStatusCode();
        Assert.Contains(provider.Requests, r => r.Token == "session" && r.Body.Contains("phone_change"));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(route + "/verify", new { phone = "+380501234568", code = "123456" })).StatusCode);
    }

    [Fact]
    public async Task Expired_phone_code_cannot_create_a_session()
    {
        using var host = CreateHost(new ProviderHandler { ResponseStatus = HttpStatusCode.BadRequest, ResponseBody = "{\"error_code\":\"otp_expired\"}" });
        using var client = host.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/phone/verify", new { phone = "+380501234567", code = "111111" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("auth.invalid_code", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Pending_registration_never_confirms_contacts_and_opens_a_session_only_after_the_emailed_code()
    {
        var provider = new ProviderHandler();
        using var host = CreateHost(provider);
        using var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/register-pending", new
        {
            email = "test@example.com", password = "a-valid-long-password", displayName = "Test", fullName = "Test Person",
            dateOfBirth = "1990-01-02", phone = "+380501234567", taxNumber = "3653912301"
        });
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<RegistrationResult>();
        Assert.True(result!.RequiresEmailConfirmation);
        Assert.Null(result.Session);
        var request = Assert.Single(provider.Requests);
        Assert.EndsWith("/auth/v1/signup", request.Path);
        Assert.DoesNotContain("confirm", request.Body);
        Assert.DoesNotContain("3653912301", request.Body);

        using var resend = await client.PostAsJsonAsync("/api/auth/register-pending/resend", new { email = "test@example.com" });
        Assert.Equal(HttpStatusCode.Accepted, resend.StatusCode);
        Assert.EndsWith("/resend", provider.Requests[^1].Path);
        using var invalid = await client.PostAsJsonAsync("/api/auth/register-pending/verify", new { email = "test@example.com", code = "12345a" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var verified = await client.PostAsJsonAsync("/api/auth/register-pending/verify", new { email = "test@example.com", code = "123456" });
        Assert.Equal("access-fixture", (await verified.Content.ReadFromJsonAsync<AuthSession>())!.AccessToken);
        Assert.Contains("\"type\":\"signup\"", provider.Requests[^1].Body);
    }

    [Fact]
    public async Task Wrong_current_password_is_not_reported_as_an_expired_session()
    {
        var provider = new ProviderHandler { RejectPasswords = true };
        using var host = CreateHost(provider);
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "access-fixture");
        using var response = await client.PutAsJsonAsync("/api/auth/password", new { newPassword = "new-valid-password", currentPassword = "wrong" });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("auth.invalid_current_password", await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain(provider.Requests, r => r.Body.Contains("new-valid-password"));
    }

    [Theory]
    [InlineData("otp", 1, HttpStatusCode.NoContent)]
    [InlineData("recovery", 1, HttpStatusCode.NoContent)]
    [InlineData("otp", 20, HttpStatusCode.BadRequest)]
    [InlineData("password", 1, HttpStatusCode.BadRequest)]
    public async Task Only_a_fresh_recovery_session_may_set_a_password_without_the_current_one(string method, int minutes, HttpStatusCode expected)
    {
        var claims = JsonSerializer.SerializeToUtf8Bytes(new
        {
            sub = ProviderHandler.UserId, aal = "aal1",
            amr = new[] { new { method, timestamp = DateTimeOffset.UtcNow.AddMinutes(-minutes).ToUnixTimeSeconds() } }
        });
        using var host = CreateHost(new ProviderHandler());
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            "fixture." + Convert.ToBase64String(claims).TrimEnd('=').Replace('+', '-').Replace('/', '_') + ".fixture");
        using var response = await client.PutAsJsonAsync("/api/auth/password", new { newPassword = "new-valid-password" });
        Assert.Equal(expected, response.StatusCode);
    }

    private sealed class ProviderHandler : HttpMessageHandler
    {
        public static readonly Guid UserId = Guid.Parse("61b067c6-20e4-48bb-bfa6-bbecedbaeb99");
        public List<(string Path, string Body, string? Token)> Requests { get; } = [];
        public bool Offline { get; init; }
        public bool RejectPasswords { get; init; }
        public string? ResponseContent { get; init; }
        public string? ResponseBody { get; init; }
        public HttpStatusCode ResponseStatus { get; init; } = HttpStatusCode.OK;
        private string displayName = "Test";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Offline) throw new HttpRequestException("private-provider-error");
            var path = request.RequestUri!.PathAndQuery;
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((path, body, request.Headers.Authorization?.Parameter));
            Assert.Equal("sb_publishable_test_fixture", Assert.Single(request.Headers.GetValues("apikey")));
            if (ResponseContent is not null) return new HttpResponseMessage(ResponseStatus) { Content = new StringContent(ResponseContent) };
            if (ResponseBody is not null) return new HttpResponseMessage(ResponseStatus)
            {
                Content = new StringContent(ResponseBody, System.Text.Encoding.UTF8, "application/json")
            };
            if (request.Headers.Authorization?.Parameter == "forged-token") return Json(HttpStatusCode.Unauthorized, new { error_code = "bad_jwt" });
            if (RejectPasswords && path.Contains("token?", StringComparison.Ordinal)) return Json(HttpStatusCode.BadRequest, new { error_code = "invalid_credentials" });
            if (path.Contains("token?", StringComparison.Ordinal)) return Json(HttpStatusCode.OK, new
            {
                access_token = "access-fixture", refresh_token = "rotated-refresh-fixture", expires_in = 3600, user = User()
            });

            if (path.EndsWith("/verify", StringComparison.Ordinal)) return Json(HttpStatusCode.OK, new
            {
                access_token = "access-fixture",
                refresh_token = "rotated-refresh-fixture",
                expires_in = 3600,
                user = User()
            });

            if (path.Contains("/signup", StringComparison.Ordinal)) return Json(HttpStatusCode.OK, User());
            if (path.EndsWith("/user", StringComparison.Ordinal))
            {
                if (request.Method == HttpMethod.Put)
                {
                    using var data = JsonDocument.Parse(body);
                    if (data.RootElement.TryGetProperty("data", out var metadata)) displayName = metadata.GetProperty("display_name").GetString()!;
                }
                return Json(HttpStatusCode.OK, User());
            }
            return Json(HttpStatusCode.OK, new { });
        }

        private object User() => new { id = UserId, email = "test@example.com", email_confirmed_at = "2026-01-01T00:00:00Z", user_metadata = new { display_name = displayName } };
        private static HttpResponseMessage Json(HttpStatusCode status, object value) => new(status) { Content = JsonContent.Create(value) };
    }
}
