using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using System.Net.Http.Json;
using Flenta.Application.Features.Admin;
using Flenta.Application.Features.Auth;
using Flenta.Application.Features.Cards;

namespace Flenta.Tests.Banking;

public sealed partial class PostgresApiTests
{
    [PostgresFact]
    public async Task Every_money_endpoint_stops_before_posting_without_a_confirmation()
    {
        using var host = WorkflowHost();
        using var client = Client(host, "alice");
        var id = Guid.NewGuid();
        var target = Guid.NewGuid();
        var reason = "Manual correction";
        var password = "admin-confirm-password";
        (string Path, object Body)[] commands =
        [
            ($"/api/accounts/{id}/top-ups", new { amount = 1 }),
            ("/api/transactions/internal", new { sourceAccountId = id, destinationAccountId = target, amount = 1 }),
            ("/api/transactions/iban", new { sourceAccountId = id, iban = "UA123", amount = 1 }),
            ("/api/payments", new { accountId = id, kind = "MobileTopUp", reference = "+380991234567", amount = 1 }),
            ("/api/payments/card-transfers", new { sourceAccountId = id, number = "9999999999999999", amount = 1 }),
            ("/api/finance/exchanges", new { quoteId = id }),
            ("/api/finance/purchases", new { cardId = id, amount = 1 }),
            ($"/api/goals/{id}/deposits", new { amount = 1 }),
            ($"/api/goals/{id}/withdrawals", new { amount = 1 }),
            ($"/api/admin/clients/{id}/adjustments", new { accountId = target, amount = 1, credit = true, reason, password }),
            ($"/api/admin/transactions/{id}/actions", new { compensate = true, reason, password })
        ];
        foreach (var command in commands)
        {
            using var response = await Raw(client, command.Path, command.Body, Guid.NewGuid());
            Assert.Equal(HttpStatusCode.PreconditionRequired, response.StatusCode);
            Assert.Contains("otp.required", await response.Content.ReadAsStringAsync());
        }
        await using var db = Context();
        Assert.False(await db.Transactions.AnyAsync());
        Assert.False(await db.Entries.AnyAsync());
    }

    [PostgresFact]
    public async Task Directory_failure_does_not_report_success_or_commit_local_account_changes()
    {
        using var host = WorkflowHost().WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddHttpClient("SupabaseAdminDirectory").ConfigurePrimaryHttpMessageHandler(() => new UnavailableUpdate())));
        using var admin = Client(host, "alice");
        using var result = await Send(admin, $"/api/admin/clients/{TestProfiles.Bob}/controls",
            new { blocked = true, reason = "Verification requested", password = "admin-confirm-password" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, result.StatusCode);
        await using var db = Context();
        Assert.False(await db.ClientControls.AnyAsync());
        Assert.False(await db.AdminAudit.AnyAsync());
    }

    private sealed class UnavailableUpdate() : DelegatingHandler(new AdminReadDirectory())
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            request.Method == HttpMethod.Put
                ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))
                : base.SendAsync(request, ct);
    }

    private sealed record CodeEnvelope(OperationCode Challenge);

    private static async Task<HttpResponseMessage> Raw(HttpClient client, string path, object body, Guid key,
        Guid? id = null, string? code = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key.ToString());
        if (id.HasValue) request.Headers.Add("X-Otp-Id", id.ToString());
        if (code is not null) request.Headers.Add("X-Otp-Code", code);
        return await client.SendAsync(request);
    }

    [PostgresFact]
    public async Task Confirmation_requires_same_user_body_key_and_route_and_cannot_be_replayed()
    {
        var clock = new TestClock { UtcNow = DateTimeOffset.UtcNow };
        using var host = FinanceHost(clock: clock);
        using var alice = Client(host, "alice");
        using var bob = Client(host, "bob");
        var account = await Open(alice);
        var other = await Open(alice);
        var path = $"/api/accounts/{account.Id}/top-ups";
        var body = new { amount = 10m };
        var key = Guid.NewGuid();
        async Task<OperationCode> Challenge()
        {
            using var response = await Raw(alice, path, body, key);
            Assert.Equal(HttpStatusCode.PreconditionRequired, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<CodeEnvelope>())!.Challenge;
        }
        var first = await Challenge();
        Assert.Equal(0m, await Balance(alice, account.Id));
        Assert.Equal(HttpStatusCode.Forbidden, (await Raw(bob, path, body, key, first.Id, first.DemoCode)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Raw(alice, path, new { amount = 99m }, key, first.Id, first.DemoCode)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Raw(alice, path, body, Guid.NewGuid(), first.Id, first.DemoCode)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Raw(alice, $"/api/accounts/{other.Id}/top-ups", body, key, first.Id, first.DemoCode)).StatusCode);
        var wrong = first.DemoCode == "000000" ? "111111" : "000000";
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            using var rejected = await Raw(alice, path, body, key, first.Id, wrong);
            Assert.Equal(HttpStatusCode.Forbidden, rejected.StatusCode);
            Assert.Contains(attempt == 3 ? "otp.locked" : "otp.invalid", await rejected.Content.ReadAsStringAsync());
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await Raw(alice, path, body, key, first.Id, first.DemoCode)).StatusCode);
        var expired = await Challenge();
        clock.UtcNow = expired.ExpiresAt;
        Assert.Equal(HttpStatusCode.Forbidden, (await Raw(alice, path, body, key, expired.Id, expired.DemoCode)).StatusCode);
        Assert.Equal(0m, await Balance(alice, account.Id));
        var valid = await Challenge();
        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Raw(alice, path, body, key, valid.Id, valid.DemoCode)));
        Assert.Single(responses, r => r.IsSuccessStatusCode);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Forbidden);
        Assert.Equal(10m, await Balance(alice, account.Id));
    }

    [PostgresFact]
    public async Task Blocking_denies_login_and_existing_sessions_until_unblocked()
    {
        using var host = WorkflowHost();
        using var admin = Client(host, "alice");
        using var bob = Client(host, "bob");
        using var loginHost = Host();
        using var login = loginHost.CreateClient();
        var path = $"/api/admin/clients/{TestProfiles.Bob}/controls";
        var credentials = new { email = "bob@example.com", password = "confirm-card-password" };
        var block = new { blocked = true, cardsFrozen = false, reason = "Verification requested", password = "admin-confirm-password" };
        (await bob.GetAsync("/api/profile")).EnsureSuccessStatusCode();
        (await Send(admin, path, block)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await bob.GetAsync("/api/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await login.PostAsJsonAsync("/api/auth/login", credentials)).StatusCode);
        using var refresh = await login.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = "bob-refresh" });
        Assert.Equal(HttpStatusCode.Forbidden, refresh.StatusCode);
        (await Send(admin, path, new { cardsFrozen = true, block.password, block.reason })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await bob.GetAsync("/api/profile")).StatusCode);
        (await Send(admin, path, new { blocked = false, block.password, block.reason })).EnsureSuccessStatusCode();
        Assert.True((await admin.GetFromJsonAsync<AdminClientDetail>($"/api/admin/clients/{TestProfiles.Bob}"))!.CardsFrozen);
        (await login.PostAsJsonAsync("/api/auth/login", credentials)).EnsureSuccessStatusCode();
    }

    [PostgresFact]
    public async Task Individual_freeze_is_owner_scoped_and_independent_of_bulk_controls()
    {
        using var host = WorkflowHost();
        using var admin = Client(host, "alice");
        using var bob = Client(host, "bob");
        var account = await Open(bob);
        var first = await Issue(bob, account.Id);
        var second = await Issue(bob, account.Id);
        var path = $"/api/admin/clients/{TestProfiles.Bob}";
        var target = $"{path}/cards/{first.Id}/controls";
        var command = new { frozen = true, reason = "Card reported lost", password = "admin-confirm-password" };
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(bob, target, command)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(admin, target, command with { password = "bad" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(admin, $"{path}/cards/{Guid.NewGuid()}/controls", command)).StatusCode);
        (await Send(admin, target, command)).EnsureSuccessStatusCode();
        var cards = (await admin.GetFromJsonAsync<AdminClientDetail>(path))!.Cards!;
        Assert.True(cards.Single(c => c.Id == first.Id).IndividuallyFrozen);
        Assert.False(cards.Single(c => c.Id == second.Id).IndividuallyFrozen);
        foreach (var frozen in new[] { true, false })
            (await Send(admin, path + "/controls", new { blocked = false, cardsFrozen = frozen, command.reason, command.password })).EnsureSuccessStatusCode();
        Assert.True((await bob.GetFromJsonAsync<CardResponse>($"/api/cards/{first.Id}"))!.AdminFrozen);
        using var denied = await Send(bob, "/api/finance/purchases", new { cardId = first.Id, amount = 5m });
        Assert.Contains("card.unavailable", await denied.Content.ReadAsStringAsync());
        (await Send(admin, target, command with { frozen = false })).EnsureSuccessStatusCode();
        Assert.False((await bob.GetFromJsonAsync<CardResponse>($"/api/cards/{first.Id}"))!.AdminFrozen);
    }
}
