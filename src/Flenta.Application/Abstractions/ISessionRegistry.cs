namespace Flenta.Application.Abstractions;

public sealed record DeviceSession(Guid Id, string Device, DateTimeOffset LastActive, bool Current);

public interface ISessionRegistry
{
    Task TrackAsync(Guid owner, string validatedToken, string device, CancellationToken ct);
    Task<List<DeviceSession>> ListAsync(Guid owner, string token, CancellationToken ct);
    Task EndAsync(Guid owner, string token, Guid target, CancellationToken ct);
    Task SignOutAsync(Guid owner, string token, bool others, CancellationToken ct);
}
