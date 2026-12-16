using Flenta.Application.Abstractions;
using Flenta.Application.Features.Auth;

namespace Flenta.Tests.Domain;

/// <summary>Unit tests for the sandbox OTP (confirmation codes for money operations).</summary>
public sealed class OperationCodesTests
{
    private static readonly Guid Owner = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Other = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private const string Binding = "operation-binding";

    private sealed class TestClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = now;
    }

    private static (OperationCodes Codes, TestClock Clock) Create()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero));
        return (new OperationCodes(clock), clock);
    }

    private static string Wrong(string code) => code == "000000" ? "111111" : "000000";

    [Fact]
    public void A_correct_code_is_accepted_once_and_cannot_be_replayed()
    {
        var (codes, _) = Create();
        var issued = codes.Issue(Owner, Binding);

        Assert.Equal(6, issued.DemoCode.Length);
        Assert.Equal(CodeResult.Accepted, codes.Consume(Owner, Binding, issued.Id, issued.DemoCode, out _));
        Assert.Equal(CodeResult.Expired, codes.Consume(Owner, Binding, issued.Id, issued.DemoCode, out _));
    }

    [Fact]
    public void Three_wrong_attempts_lock_the_code_and_a_later_correct_code_no_longer_works()
    {
        var (codes, _) = Create();
        var issued = codes.Issue(Owner, Binding);
        var wrong = Wrong(issued.DemoCode);

        Assert.Equal(3, issued.Remaining);
        Assert.Equal(CodeResult.Invalid, codes.Consume(Owner, Binding, issued.Id, wrong, out var left1));
        Assert.Equal(2, left1);
        Assert.Equal(CodeResult.Invalid, codes.Consume(Owner, Binding, issued.Id, wrong, out var left2));
        Assert.Equal(1, left2);
        Assert.Equal(CodeResult.Locked, codes.Consume(Owner, Binding, issued.Id, wrong, out var left3));
        Assert.Equal(0, left3);
        Assert.Equal(CodeResult.Expired, codes.Consume(Owner, Binding, issued.Id, issued.DemoCode, out _));
    }

    [Fact]
    public void A_code_expires_after_two_minutes()
    {
        var (codes, clock) = Create();
        var issued = codes.Issue(Owner, Binding);

        clock.UtcNow = clock.UtcNow.AddMinutes(2);

        Assert.Equal(CodeResult.Expired, codes.Consume(Owner, Binding, issued.Id, issued.DemoCode, out _));
    }

    [Fact]
    public void A_code_still_works_just_before_it_expires()
    {
        var (codes, clock) = Create();
        var issued = codes.Issue(Owner, Binding);

        clock.UtcNow = clock.UtcNow.AddMinutes(2).AddTicks(-1);

        Assert.Equal(CodeResult.Accepted, codes.Consume(Owner, Binding, issued.Id, issued.DemoCode, out _));
    }

    [Fact]
    public void A_code_is_bound_to_its_owner_and_operation()
    {
        var (codes, _) = Create();
        var issued = codes.Issue(Owner, Binding);

        Assert.Equal(CodeResult.Expired, codes.Consume(Other, Binding, issued.Id, issued.DemoCode, out _));
        var again = codes.Issue(Owner, Binding);
        Assert.Equal(CodeResult.Expired, codes.Consume(Owner, "another-operation", again.Id, again.DemoCode, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12 456")]
    [InlineData("abcdef")]
    public void Malformed_codes_are_rejected_without_accepting(string code)
    {
        var (codes, _) = Create();
        var issued = codes.Issue(Owner, Binding);

        Assert.Equal(CodeResult.Invalid, codes.Consume(Owner, Binding, issued.Id, code, out var remaining));
        Assert.Equal(2, remaining);
    }

    [Fact]
    public void The_twenty_first_pending_code_for_one_user_is_rate_limited()
    {
        var (codes, _) = Create();
        for (var i = 0; i < 20; i++) codes.Issue(Owner, Binding + i);

        var error = Assert.Throws<ApplicationFailureException>(() => codes.Issue(Owner, Binding));
        Assert.Equal(FailureKind.RateLimited, error.Kind);
        Assert.Equal("otp.rate_limited", error.Code);
        // Another user is not affected.
        codes.Issue(Other, Binding);
    }
}