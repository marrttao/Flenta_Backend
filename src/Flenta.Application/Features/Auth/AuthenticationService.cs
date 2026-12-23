using System.Text.RegularExpressions;
using Flenta.Application.Abstractions;
using Flenta.Domain.Entities;
using Flenta.Domain.Exceptions;
using Flenta.Domain.ValueObjects;

namespace Flenta.Application.Features.Auth;

public sealed partial class AuthenticationService(IIdentityProvider identityProvider, Abstractions.Admin.IAdminWorkflowRepository controls)
{
    public async Task<RegistrationResult> RegisterAsync(string email, string password, string displayName, string codeChallenge, CancellationToken cancellationToken, string? contactPhone = null)
    {
        var address = EmailAddress.Create(email);
        ValidatePassword(password);
        var name = UserProfile.NormalizeDisplayName(displayName);
        ValidateChallenge(codeChallenge);
        var result = await identityProvider.RegisterAsync(address.Value, password, name, codeChallenge, cancellationToken,
            string.IsNullOrWhiteSpace(contactPhone) ? null : PhoneNumber.Require(contactPhone));
        if (result.Session is not null) await RequireActiveAsync(result.Session, cancellationToken);
        return result;
    }

    public async Task<AuthSession> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        var address = EmailAddress.Create(email);
        RequireValue(password, "password", 128);
        return await RequireActiveAsync(await identityProvider.LoginAsync(address.Value, password, cancellationToken), cancellationToken);
    }

    public async Task<AuthSession> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        RequireValue(refreshToken, "refresh_token", 4096);
        return await RequireActiveAsync(await identityProvider.RefreshAsync(refreshToken, cancellationToken), cancellationToken);
    }

    public async Task<AuthSession> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken cancellationToken)
    {
        RequireValue(code, "code", 4096);
        if (codeVerifier is null || !VerifierPattern().IsMatch(codeVerifier))
        {
            throw new DomainValidationException("auth.invalid_verifier", "A valid PKCE verifier is required.");
        }
        return await RequireActiveAsync(await identityProvider.ExchangeCodeAsync(code, codeVerifier, cancellationToken), cancellationToken);
    }

    internal async Task<AuthSession> RequireActiveAsync(AuthSession session, CancellationToken ct)
    {
        if (!await controls.IsBlockedAsync(session.User.Id, ct)) return session;
        try { await identityProvider.LogoutAsync(session.AccessToken, ct); }
        catch (ApplicationFailureException) { /* The local block still denies every request. */ }
        throw new ApplicationFailureException(FailureKind.Forbidden, "auth.blocked", "Account blocked. Contact support.");
    }

    public Task RecoverAsync(string email, CancellationToken cancellationToken)
    {
    var address = EmailAddress.Create(email);
    return identityProvider.SendRecoveryEmailAsync(address.Value, cancellationToken);
    }

    public async Task<AuthSession> VerifyRecoveryCodeAsync(string email, string code, CancellationToken cancellationToken)
    {
    var address = EmailAddress.Create(email);

    if (code is null || !RecoveryCodePattern().IsMatch(code))
    {
        throw new DomainValidationException("auth.invalid_code", "A valid six-digit recovery code is required.");
    }

    var session = await identityProvider.VerifyRecoveryCodeAsync(address.Value, code, cancellationToken);
    return await RequireActiveAsync(session, cancellationToken);
    }

    public Task ChangePasswordAsync(string accessToken, string newPassword, CancellationToken cancellationToken)
    {
        ValidatePassword(newPassword);
        return identityProvider.ChangePasswordAsync(accessToken, newPassword, cancellationToken);
    }

    public Task LogoutAsync(string accessToken, CancellationToken cancellationToken) => identityProvider.LogoutAsync(accessToken, cancellationToken);

    public async Task<AuthSession> RegisterPendingAsync(string email, string password, string displayName,
        string fullName, DateOnly dateOfBirth, string? contactPhone, string taxNumber, CancellationToken cancellationToken)
    {
        var address = EmailAddress.Create(email);
        ValidatePassword(password);
        var name = UserProfile.NormalizeDisplayName(displayName);
        ValidateFullName(fullName);
        var tax = Rnokpp.Parse(taxNumber).Value;
        var phone = string.IsNullOrWhiteSpace(contactPhone) ? null : PhoneNumber.Require(contactPhone);
        var session = await identityProvider.RegisterPendingAsync(address.Value, password, name,
            fullName.Trim(), dateOfBirth, phone, tax, cancellationToken);
        return await RequireActiveAsync(session, cancellationToken);
    }

    private static void ValidateFullName(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length is < 2 or > 100
            || trimmed.Any(char.IsControl)
            || !Regex.IsMatch(trimmed, @"\A\p{L}+(?:[ '-]\p{L}+)*\z", RegexOptions.CultureInvariant))
            throw new DomainValidationException("profile.invalid_full_name", "Full name must contain 2–100 letters.");
    }

    internal static void ValidatePassword(string? password)
    {
        if (password is null || password.Length is < 12 or > 128)
        {
            throw new DomainValidationException("password.invalid_length", "Password must contain 12–128 characters.");
        }
    }

    private static void ValidateChallenge(string? challenge)
    {
        if (challenge is null || !ChallengePattern().IsMatch(challenge))
        {
            throw new DomainValidationException("auth.invalid_challenge", "A valid S256 PKCE challenge is required.");
        }
    }

    private static void RequireValue(string? value, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
        {
            throw new DomainValidationException($"auth.invalid_{field}", $"A valid {field} is required.");
        }
    }

    [GeneratedRegex(@"\A[0-9]{6}\z", RegexOptions.CultureInvariant)]
    private static partial Regex RecoveryCodePattern();

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{43}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ChallengePattern();

    [GeneratedRegex(@"\A[A-Za-z0-9._~-]{43,128}\z", RegexOptions.CultureInvariant)]
    private static partial Regex VerifierPattern();
}
