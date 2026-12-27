using Flenta.Application.Features.Auth;

namespace Flenta.Application.Abstractions;

public interface IIdentityProvider
{
    Task<RegistrationResult> RegisterAsync(string email, string password, string displayName, string codeChallenge, CancellationToken cancellationToken, string? contactPhone = null);
    Task<AuthSession> LoginAsync(string email, string password, CancellationToken cancellationToken);
    Task<AuthSession> RefreshAsync(string refreshToken, CancellationToken cancellationToken);
    Task<AuthSession> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken cancellationToken);
    Task SendRecoveryEmailAsync(string email, CancellationToken cancellationToken);
    Task<AuthSession> VerifyRecoveryCodeAsync(string email, string code, CancellationToken cancellationToken);
    Task ChangePasswordAsync(string accessToken, string newPassword, CancellationToken cancellationToken);
    Task LogoutAsync(string accessToken, CancellationToken cancellationToken);
    Task<RegistrationResult> RegisterPendingAsync(string email, string password, string displayName, string fullName, DateOnly dateOfBirth, string? contactPhone, CancellationToken cancellationToken);
    Task<AuthSession> VerifyRegistrationCodeAsync(string email, string code, CancellationToken cancellationToken);
    Task ResendRegistrationCodeAsync(string email, CancellationToken cancellationToken);
}
