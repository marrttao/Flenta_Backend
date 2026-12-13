using System.Net;
using System.Net.Http.Json;
using Flenta.Application.Features.Finance;
using Flenta.Application.Features.Transactions;

namespace Flenta.Tests.Banking;

public sealed partial class PostgresApiTests
{
    [PostgresFact]
    public async Task Compensated_top_up_no_longer_contributes_to_income()
    {
        using var host = WorkflowHost();
        using var admin = Client(host, "alice");
        using var bob = Client(host, "bob");
        var account = await Open(bob);
        var credit = await Operation(bob, $"/api/accounts/{account.Id}/top-ups", new { amount = 100m });
        Assert.Equal(100m, (await CurrentAnalytics(bob)).Income);
        (await Send(admin, $"/api/admin/transactions/{credit.Id}/actions",
            new { compensate = true, reason = "Reverse test credit", password = "admin-confirm-password" })).EnsureSuccessStatusCode();
        var result = await CurrentAnalytics(bob);
        Assert.Equal(0, result.Income);
        Assert.Equal(0, result.Expenses);
    }

    [PostgresFact]
    public async Task History_filters_before_pagination_and_isolates_recipient_names()
    {
        using var host = Host();
        using var alice = Client(host, "alice");
        using var bob = Client(host, "bob");
        using var mallory = Client(host, "mallory");
        var a = await Open(alice);
        var b = await Open(bob);
        await Operation(alice, $"/api/accounts/{a.Id}/top-ups", new { amount = 500m });
        (await alice.PostAsJsonAsync("/api/recipients", new { name = "Private Name", iban = b.Iban })).EnsureSuccessStatusCode();
        var first = await Operation(alice, "/api/transactions/iban", new { sourceAccountId = a.Id, iban = b.Iban, amount = 45.19m, memo = "Lunch" });
        await Operation(alice, "/api/transactions/iban", new { sourceAccountId = a.Id, iban = b.Iban, amount = 50m, memo = "Dinner" });
        const string path = "/api/transactions?";
        foreach (var filter in new[] { "q=lunch", "q=45,19", "q=private&limit=1&offset=1", "kind=IbanTransfer&status=Completed&offset=1" })
            Assert.Equal(first.Id, Assert.Single((await alice.GetFromJsonAsync<TransactionResponse[]>(path + filter))!).Id);
        Assert.Single((await alice.GetFromJsonAsync<TransactionResponse[]>(path + "q=Top%20up"))!);
        Assert.Empty((await alice.GetFromJsonAsync<TransactionResponse[]>(path + "q=%25"))!);
        Assert.Empty((await bob.GetFromJsonAsync<TransactionResponse[]>(path + "q=Private"))!);
        Assert.Empty((await mallory.GetFromJsonAsync<TransactionResponse[]>(path + "q=Lunch"))!);
        Assert.Empty((await alice.GetFromJsonAsync<TransactionResponse[]>(path + "through=2000-01-01"))!);
        foreach (var invalid in new[] { "kind=Unknown", "status=45", "from=2026-02-01&through=2026-01-01" })
            Assert.Equal(HttpStatusCode.BadRequest, (await alice.GetAsync(path + invalid)).StatusCode);
    }

    private static async Task<CurrencyAnalytics> CurrentAnalytics(HttpClient client)
    {
        var today = DateTime.UtcNow;
        var response = await client.GetFromJsonAsync<AnalyticsResponse>($"/api/finance/analytics?from={today.AddDays(-1):yyyy-MM-dd}&through={today:yyyy-MM-dd}");
        return response!.Currencies.Single(c => c.Currency == "UAH");
    }

    [PostgresFact]
    public async Task Spending_includes_payments_and_cash_without_counting_rejections_as_purchases()
    {
        using var host = Host();
        using var alice = Client(host, "alice");
        var account = await Open(alice);
        await Operation(alice, $"/api/accounts/{account.Id}/top-ups", new { amount = 200m });
        var card = await Issue(alice, account.Id);
        await Operation(alice, "/api/payments", new { accountId = account.Id, amount = 20m, kind = "MobileTopUp", reference = "+380501234567" });
        await Operation(alice, "/api/payments", new { accountId = account.Id, amount = 30m, kind = "LoanRepayment", reference = "TEST-1234" });
        await Operation(alice, "/api/finance/purchases", new { cardId = card.Id, amount = 40m, channel = "CashWithdrawal" });
        var rejected = await Operation(alice, "/api/payments", new { accountId = account.Id, amount = 300m, kind = "LoanRepayment", reference = "TEST-4321" });
        Assert.Equal("Rejected", rejected.Status);
        var report = await CurrentAnalytics(alice);
        Assert.Equal(200m, report.Income);
        Assert.Equal(90m, report.Expenses);
        Assert.Equal(0, report.Purchases);
    }
}
