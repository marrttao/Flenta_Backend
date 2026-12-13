using Flenta.Application.Features.Auth;

namespace Flenta.Application.Abstractions;

public interface IPhoneProvider
{
    Task RegisterAsync(string phone, string password, string name, CancellationToken ct);
    Task RecoverAsync(string phone, CancellationToken ct);
    Task<AuthSession> VerifyAsync(string phone, string code, CancellationToken ct);
    Task ChangeAsync(string token, string phone, CancellationToken ct);
    Task VerifyChangeAsync(string token, string phone, string code, CancellationToken ct);
}
