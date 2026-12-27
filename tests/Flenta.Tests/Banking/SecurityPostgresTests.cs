using System.Net;
using System.Net.Http.Json;
using Flenta.Application.Features.Cards;
using Microsoft.EntityFrameworkCore;

namespace Flenta.Tests.Banking;

public sealed partial class PostgresApiTests
{
    [PostgresFact]
    public async Task Every_private_table_is_closed_to_browser_roles()
    {
        await using var db = Context();
        var open = await db.Database.SqlQueryRaw<string>("""
            SELECT n.nspname || '.' || c.relname AS "Value" FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relkind = 'r' AND n.nspname IN ('banking','kyc') AND NOT c.relrowsecurity
            """).ToListAsync();
        Assert.Empty(open);
    }

    [PostgresFact]
    public async Task Personal_details_are_stored_encrypted_and_replaced_in_place()
    {
        using var host = Host();
        using var alice = Client(host, "alice");
        foreach (var number in new[] { "123456789", "987654321" })
        {
            using var saved = await alice.PostAsJsonAsync("/api/kyc/personal-details", new
            {
                fullName = "Test Person", taxNumber = "3653912301", documentType = "id_card",
                documentNumber = number, dateOfIssue = "2020-01-02", issuingAuthority = "1234"
            });
            saved.EnsureSuccessStatusCode();
            Assert.Contains(number, await saved.Content.ReadAsStringAsync());
        }
        await using var db = Context();
        var row = await db.Database.SqlQueryRaw<string>("SELECT row_to_json(d)::text AS \"Value\" FROM kyc.personal_details d").SingleAsync();
        Assert.Contains("v1.", row);
        foreach (var secret in new[] { "3653912301", "123456789", "987654321", "Test Person" }) Assert.DoesNotContain(secret, row);
    }

    [PostgresFact]
    public async Task Card_pin_can_be_set_and_changed_but_not_guessed()
    {
        using var host = Host();
        using var alice = Client(host, "alice");
        var card = await Issue(alice, (await Open(alice)).Id);
        (await alice.PostAsJsonAsync($"/api/cards/{card.Id}/pin", new { pin = "1357" })).EnsureSuccessStatusCode();
        (await alice.PutAsJsonAsync($"/api/cards/{card.Id}/pin", new { currentPin = "1357", newPin = "2468" })).EnsureSuccessStatusCode();
        using var right = await alice.PostAsJsonAsync($"/api/cards/{card.Id}/pin/verify", new { pin = "2468" });
        Assert.True(await right.Content.ReadFromJsonAsync<bool>());
        for (var attempt = 0; attempt < 8; attempt++)
        {
            using var wrong = await alice.PostAsJsonAsync($"/api/cards/{card.Id}/pin/verify", new { pin = "1111" });
            Assert.False(await wrong.Content.ReadFromJsonAsync<bool>());
        }
        using var limited = await alice.PostAsJsonAsync($"/api/cards/{card.Id}/pin/verify", new { pin = "2468" });
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.InRange(int.Parse(Assert.Single(limited.Headers.GetValues("Retry-After"))), 61, 900);
    }
}
