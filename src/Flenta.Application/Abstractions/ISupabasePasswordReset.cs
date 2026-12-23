using Flenta.Application.Features.Auth;

namespace Flenta.Application.Abstractions;

public interface ISupabasePasswordReset
{
    Task SetPasswordAsync(
        Guid userId,
        string newPassword,
        CancellationToken cancellationToken);

    Task<AuthSession> CreateSessionAsync(
        Guid userId,
        CancellationToken cancellationToken);

    Task<string?> GetEmailAsync(Guid userId, CancellationToken ct);
}