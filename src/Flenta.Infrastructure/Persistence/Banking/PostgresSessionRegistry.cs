using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Flenta.Application.Abstractions;
using Flenta.Application.Features.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Flenta.Infrastructure.Persistence.Banking;

internal sealed class LoginSession
{
    public Guid OwnerId { get; init; }
    public Guid Id { get; init; }
    public required string Device { get; init; }
    public DateTimeOffset LastActive { get; set; }
    public bool Revoked { get; set; }
}

internal sealed class PostgresSessionRegistry(BankingDbContext db, IOptions<BankingOptions> options) : ISessionRegistry
{
    // The caller has already authenticated the exact token with the identity provider.
    private static Guid Key(Guid owner, string token)
    {
        var parts = token.Split('.');
        if (parts.Length == 1)
            return new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(token)).AsSpan(0, 16));

        try
        {
            var part = parts[1].Replace('-', '+').Replace('_', '/');
            using var doc = JsonDocument.Parse(Convert.FromBase64String(part.PadRight((part.Length + 3) / 4 * 4, '=')));
            var root = doc.RootElement;
            if (parts.Length == 3 && root.TryGetProperty("sub", out var sub) && sub.GetGuid() == owner)
            {
                // Standard Supabase JWT: use the session_id claim when present.
                if (root.TryGetProperty("session_id", out var session) && session.GetGuid() is var id && id != Guid.Empty)
                    return id;

                // Fallback for tokens without a session_id claim (e.g. test fixtures):
                // derive a stable per-token key from its hash.
                return new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(token)).AsSpan(0, 16));
            }
        }
        catch (Exception e) when (e is FormatException or JsonException or InvalidOperationException) { }
        throw Invalid();
    }

    private static ApplicationFailureException Invalid() =>
        new(FailureKind.Unauthorized, "auth.invalid_session", "Session ended. Sign in again.");

    public async Task TrackAsync(Guid owner, string validatedToken, string device, CancellationToken ct)
    {
        if (!options.Value.Enabled) return;
        var id = Key(owner, validatedToken);
        var count = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO banking.login_sessions AS s ("OwnerId", "Id", "Device", "LastActive", "Revoked")
            VALUES ({owner}, {id}, {device}, now(), FALSE)
            ON CONFLICT ("OwnerId", "Id") DO UPDATE SET "LastActive" = GREATEST(s."LastActive", now())
            WHERE NOT s."Revoked"
            """, ct);
        if (count == 0) throw Invalid();
    }

    private IQueryable<LoginSession> Active(Guid owner)
    {
        if (!options.Value.Enabled)
            throw new ApplicationFailureException(FailureKind.Unavailable, "auth.sessions_unavailable", "Session storage unavailable.");
        return db.Set<LoginSession>().Where(s => s.OwnerId == owner && !s.Revoked);
    }

    public Task<List<DeviceSession>> ListAsync(Guid owner, string token, CancellationToken ct)
    {
        var current = Key(owner, token);
        return Active(owner).OrderByDescending(s => s.Id == current).ThenByDescending(s => s.LastActive)
            .Select(s => new DeviceSession(s.Id, s.Device, s.LastActive, s.Id == current)).ToListAsync(ct);
    }

    public async Task EndAsync(Guid owner, string token, Guid target, CancellationToken ct)
    {
        if (target == Key(owner, token))
            throw new ApplicationFailureException(FailureKind.InvalidRequest, "auth.current_session", "Use sign out for this device.");
        if (await Active(owner).Where(s => s.Id == target).ExecuteUpdateAsync(set => set.SetProperty(s => s.Revoked, true), ct) == 0)
            throw new ApplicationFailureException(FailureKind.NotFound, "auth.session_missing", "Session not found.");
    }

    public async Task SignOutAsync(Guid owner, string token, bool others, CancellationToken ct)
    {
        if (!options.Value.Enabled) return;
        var current = Key(owner, token);
        await Active(owner).Where(s => others ? s.Id != current : s.Id == current)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Revoked, true), ct);
    }
}
