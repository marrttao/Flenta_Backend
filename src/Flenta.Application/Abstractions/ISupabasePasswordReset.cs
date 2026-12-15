
namespace Flenta.Application.Abstractions;

public interface ISupabasePasswordReset
{
    Task SetPasswordAsync(
        Guid userId,
        string newPassword,
        CancellationToken cancellationToken);
}
