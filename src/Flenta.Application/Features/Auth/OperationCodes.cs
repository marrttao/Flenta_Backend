using System.Security.Cryptography;
using System.Text;
using Flenta.Application.Abstractions;

namespace Flenta.Application.Features.Auth;

public sealed record OperationCode(Guid Id, string DemoCode, DateTimeOffset ExpiresAt, int Remaining);
public enum CodeResult { Accepted, Invalid, Expired, Locked }

// A single-process sandbox. A restart invalidates outstanding confirmations.
public sealed class OperationCodes(IClock clock)
{
    private sealed record Pending(Guid Owner, string Binding, byte[] Digest, DateTimeOffset Until, int Attempts);
    private readonly Dictionary<Guid, Pending> pending = [];
    private readonly Lock gate = new();
    private static byte[] Digest(Guid id, string code) => SHA256.HashData(Encoding.UTF8.GetBytes($"{id:N}/{code}"));

    public OperationCode Issue(Guid owner, string binding)
    {
        lock (gate)
        {
            var now = clock.UtcNow;
            foreach (var id in pending.Where(p => p.Value.Until <= now).Select(p => p.Key).ToArray()) pending.Remove(id);
            if (pending.Count >= 10000 || pending.Values.Count(p => p.Owner == owner) >= 20)
                throw new ApplicationFailureException(FailureKind.RateLimited, "otp.rate_limited", "Too many confirmations. Try again later.");
            var idCode = Guid.NewGuid();
            var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
            var until = now.AddMinutes(2);
            pending.Add(idCode, new(owner, binding, Digest(idCode, code), until, 3));
            return new(idCode, code, until, 3);
        }
    }

    public CodeResult Consume(Guid owner, string binding, Guid id, string code, out int remaining)
    {
        lock (gate)
        {
            remaining = 0;
            if (!pending.TryGetValue(id, out var entry) || entry.Owner != owner || entry.Binding != binding)
                return CodeResult.Expired;
            pending.Remove(id);
            if (entry.Until <= clock.UtcNow) return CodeResult.Expired;
            if (code.Length == 6 && code.All(char.IsAsciiDigit) &&
                CryptographicOperations.FixedTimeEquals(entry.Digest, Digest(id, code))) return CodeResult.Accepted;
            remaining = entry.Attempts - 1;
            if (remaining == 0) return CodeResult.Locked;
            pending.Add(id, entry with { Attempts = remaining });
            return CodeResult.Invalid;
        }
    }
}
