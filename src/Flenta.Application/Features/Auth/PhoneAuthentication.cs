using Flenta.Application.Abstractions;
using Flenta.Domain.Entities;

namespace Flenta.Application.Features.Auth;

public sealed class PhoneAuthentication(IPhoneProvider provider, IIdentityProvider identity,
    AuthenticationService authentication, IUserProfileRepository profiles, ICurrentUser current)
{
    public Task RegisterAsync(string phone, string password, string displayName, CancellationToken ct)
    {
        AuthenticationService.ValidatePassword(password);
        return provider.RegisterAsync(PhoneNumber.Require(phone), password, UserProfile.NormalizeDisplayName(displayName), ct);
    }

    public Task RecoverAsync(string phone, CancellationToken ct) => provider.RecoverAsync(PhoneNumber.Require(phone), ct);

    public async Task<AuthSession> AuthenticateAsync(string input, string? password, string? code, CancellationToken ct)
    {
        var phone = PhoneNumber.Require(input);
        var result = code != null ? await provider.VerifyAsync(phone, code, ct) : await identity.LoginAsync(phone, password!, ct);
        if (!result.User.PhoneConfirmed || result.User.Phone != phone) throw Unconfirmed();
        return await authentication.RequireActiveAsync(result, ct);
    }

    public Task ChangeAsync(string phone, CancellationToken ct) =>
        provider.ChangeAsync(current.AccessToken, PhoneNumber.Require(phone), ct);

    public async Task<ProfileResponse> ConfirmChangeAsync(string input, string code, CancellationToken ct)
    {
        var phone = PhoneNumber.Require(input);
        await provider.VerifyChangeAsync(current.AccessToken, phone, code, ct);
        var updated = await profiles.GetCurrentAsync(current.AccessToken, ct);
        if (updated.Id != current.Profile.Id || !updated.PhoneConfirmed || updated.Phone != phone) throw Unconfirmed();
        return Profile.ProfileService.ToResponse(updated);
    }

    private static ApplicationFailureException Unconfirmed() =>
        new(FailureKind.Forbidden, "auth.phone_not_confirmed", "Phone confirmation required.");
}
