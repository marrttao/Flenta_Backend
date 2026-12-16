using Flenta.Domain.Entities;
using Flenta.Domain.Exceptions;
using Flenta.Domain.ValueObjects;

namespace Flenta.Tests.Domain;

/// <summary>Unit tests for card monthly limits and payment channel switches.</summary>
public sealed class VirtualCardLimitTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static VirtualCard NewCard() =>
        new(Guid.NewGuid(), Guid.NewGuid(), "4242", "protected-data", "fingerprint", 12, 2030, Now);

    private static Money Uah(decimal amount) => Money.FromDecimal(amount);

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("10.005")]
    public void A_limit_must_be_a_positive_amount_with_at_most_two_decimals(string limit)
    {
        var card = NewCard();

        Assert.Throws<DomainValidationException>(() => card.Configure(true, true, true, decimal.Parse(limit, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void A_purchase_up_to_exactly_the_limit_is_allowed_and_one_kopiyka_more_is_not()
    {
        var card = NewCard();
        card.Configure(true, true, true, 100m);

        card.EnsureCanPurchase(Uah(100m), "Online", Now);
        var error = Assert.Throws<DomainValidationException>(() => card.EnsureCanPurchase(Money.FromMinorUnits(10001), "Online", Now));
        Assert.Equal("card.monthly_limit", error.Code);
    }

    [Fact]
    public void Spending_in_the_same_month_reduces_the_remaining_limit()
    {
        var card = NewCard();
        card.Configure(true, true, true, 100m);
        card.RecordPurchase(Uah(60m), Now);

        card.EnsureCanPurchase(Uah(40m), "Online", Now.AddDays(1));
        var error = Assert.Throws<DomainValidationException>(() => card.EnsureCanPurchase(Uah(40.01m), "Online", Now.AddDays(1)));
        Assert.Equal("card.monthly_limit", error.Code);
    }

    [Fact]
    public void The_spent_amount_resets_in_a_new_month()
    {
        var card = NewCard();
        card.Configure(true, true, true, 100m);
        card.RecordPurchase(Uah(100m), Now);

        var nextMonth = new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

        card.EnsureCanPurchase(Uah(100m), "Online", nextMonth);
    }

    [Theory]
    [InlineData("Online")]
    [InlineData("Contactless")]
    [InlineData("CashWithdrawal")]
    public void A_disabled_channel_is_rejected_while_the_others_still_work(string disabled)
    {
        var card = NewCard();
        card.Configure(disabled != "Online", disabled != "Contactless", disabled != "CashWithdrawal", 1000m);

        var error = Assert.Throws<DomainValidationException>(() => card.EnsureCanPurchase(Uah(1m), disabled, Now));
        Assert.Equal("card.channel_disabled", error.Code);
        foreach (var channel in new[] { "Online", "Contactless", "CashWithdrawal" }.Where(c => c != disabled))
            card.EnsureCanPurchase(Uah(1m), channel, Now);
    }

    [Fact]
    public void An_unknown_channel_is_rejected()
    {
        var card = NewCard();

        var error = Assert.Throws<DomainValidationException>(() => card.EnsureCanPurchase(Uah(1m), "Teleport", Now));
        Assert.Equal("card.channel_disabled", error.Code);
    }

    [Fact]
    public void A_blocked_frozen_or_expired_card_cannot_purchase()
    {
        var blocked = NewCard(); blocked.Block();
        var frozen = NewCard(); frozen.SetIndividualFreeze(true);
        var adminFrozen = NewCard(); adminFrozen.SetAdminFrozen(true);
        var expired = NewCard();

        foreach (var card in new[] { blocked, frozen, adminFrozen })
            Assert.Equal("card.unavailable", Assert.Throws<DomainValidationException>(() => card.EnsureCanPurchase(Uah(1m), "Online", Now)).Code);
        Assert.Equal("card.unavailable", Assert.Throws<DomainValidationException>(() => expired.EnsureCanPurchase(Uah(1m), "Online", new DateTimeOffset(2031, 1, 1, 0, 0, 0, TimeSpan.Zero))).Code);
    }

    [Fact]
    public void A_closed_card_cannot_be_reconfigured()
    {
        var card = NewCard();
        card.Close();

        Assert.Equal("card.closed", Assert.Throws<DomainValidationException>(() => card.Configure(true, true, true, 100m)).Code);
    }
}