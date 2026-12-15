using Microsoft.AspNetCore.Hosting;
using Flenta.Infrastructure.Configuration;
using System.Net;
using System.Net.Http.Json;
using Flenta.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Flenta.Tests.Banking;

public sealed partial class PostgresApiTests
{
    private sealed class SignOutHandler : HttpMessageHandler
    {
        public bool Called { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("/auth/v1/logout?scope=others", request.RequestUri!.PathAndQuery);
            Assert.Equal("bob", request.Headers.Authorization?.Parameter);
            Called = true;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        }
    }

    [PostgresFact]
    public async Task Sign_out_others_prevents_reissuing_a_revoked_session_on_refresh()
    {
        var provider = new SignOutHandler();
        using var parent = Host();
        using var host = parent.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.Configure<SupabaseOptions>(o =>
            {
                o.Enabled = true;
                o.Url = "http://127.0.0.1:9999";
                o.PublishableKey = "sb_publishable_test_fixture";
            });
            services.AddHttpClient("SupabaseAuthClient").ConfigurePrimaryHttpMessageHandler(() => provider);
        }));
        using var current = Client(host, "bob");
        using var other = host.CreateClient();
        const string refresh = "/api/auth/refresh";
        var body = new { refreshToken = "bob-refresh" };
        (await other.PostAsJsonAsync(refresh, body)).EnsureSuccessStatusCode();
        const string path = "/api/auth/sessions";
        Assert.Equal(2, (await current.GetFromJsonAsync<DeviceSession[]>(path))!.Length);
        Assert.Equal(HttpStatusCode.NoContent, (await current.PostAsync(path + "/sign-out-others", null)).StatusCode);
        Assert.True(provider.Called);
        var denied = await other.PostAsJsonAsync(refresh, body);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        Assert.DoesNotContain("temporary-refresh", await denied.Content.ReadAsStringAsync());
        Assert.True(Assert.Single((await current.GetFromJsonAsync<DeviceSession[]>(path))!).Current);
    }

    [PostgresFact]
    public async Task Device_session_storage_enables_row_security()
    {
        await using var db = new Npgsql.NpgsqlConnection(connection);
        await db.OpenAsync();
        await using var check = new Npgsql.NpgsqlCommand(
            "SELECT relrowsecurity FROM pg_class WHERE oid = 'banking.login_sessions'::regclass", db);
        Assert.Equal(true, await check.ExecuteScalarAsync());
    }

    [PostgresFact]
    public async Task Device_sessions_are_private_and_revocation_survives_new_requests()
    {
        const string path = "/api/auth/sessions";
        using var host = Host();
        using var alice = Client(host, "alice");
        using var second = Client(host, "second");
        using var bob = Client(host, "bob");
        second.DefaultRequestHeaders.UserAgent.ParseAdd("Chrome/1.0 (Windows)");
        var device = Assert.Single((await second.GetFromJsonAsync<DeviceSession[]>(path))!);
        Assert.True(device.Current);
        Assert.Equal("Chrome · Windows", device.Device);
        var list = (await alice.GetFromJsonAsync<DeviceSession[]>(path))!;
        Assert.Equal(2, list.Length);
        Assert.True(list[0].Current);
        Assert.False(list[1].Current);
        Assert.Single((await bob.GetFromJsonAsync<DeviceSession[]>(path))!);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"{path}/{device.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await alice.DeleteAsync($"{path}/{list[0].Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await alice.DeleteAsync($"{path}/{device.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/profile")).StatusCode);
        Assert.Single((await alice.GetFromJsonAsync<DeviceSession[]>(path))!);
        (await alice.PostAsync("/api/auth/logout", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await alice.GetAsync(path)).StatusCode);
    }

    [PostgresFact]
    public async Task Session_id_is_stable_across_access_token_rotation()
    {
        using var host = Host();
        using var scope = host.Services.CreateScope();
        var sessions = scope.ServiceProvider.GetRequiredService<ISessionRegistry>();
        var owner = TestProfiles.Alice;
        var payload = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { sub = owner, session_id = Guid.NewGuid() });
        var token = "header." + Convert.ToBase64String(payload) + ".";
        await sessions.TrackAsync(owner, token + "first", "Desktop", default);
        await sessions.TrackAsync(owner, token + "next", "Desktop", default);
        Assert.Single(await sessions.ListAsync(owner, token + "next", default));
        await sessions.TrackAsync(owner, "current", "Web", default);
        await sessions.SignOutAsync(owner, "current", true, default);
        await Assert.ThrowsAsync<Flenta.Application.Features.Auth.ApplicationFailureException>(() =>
            sessions.TrackAsync(owner, token + "rotated", "Desktop", default));
        Assert.Single(await sessions.ListAsync(owner, "current", default));
    }
}
