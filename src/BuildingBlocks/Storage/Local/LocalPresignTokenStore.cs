using System.Net;
using GhaylAI.Framework.Core.Exceptions;

namespace GhaylAI.Framework.Storage.Local;

/// <summary>Process-local, short-lived upload tokens. Each token is consumed once for its expected storage key.</summary>
public sealed class LocalPresignTokenStore
{
    private const int CleanupInterval = 64;
    private const int MaximumReservations = 4096;
    private readonly System.Threading.Lock _gate = new();
    private readonly Dictionary<string, LocalPresignToken> _tokens = new(StringComparer.Ordinal);
    private int _issued;

    public string Issue(string storageKey, string contentType, long maxBytes, TimeSpan ttl)
    {
        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow;
            if (++_issued % CleanupInterval == 0 || _tokens.Count >= MaximumReservations)
            {
                var expired = _tokens.Where(entry => entry.Value.ExpiresAt <= now).Select(entry => entry.Key).ToArray();
                foreach (var token in expired) _tokens.Remove(token);
            }
            if (_tokens.Count >= MaximumReservations)
                throw new CustomException("Local upload reservations are temporarily full.",
                    (IEnumerable<string>?)null, HttpStatusCode.ServiceUnavailable);

            var reservation = Guid.NewGuid().ToString("N");
            _tokens.Add(reservation, new(storageKey, contentType, maxBytes, now.Add(ttl)));
            return reservation;
        }
    }

    public LocalPresignToken? Consume(string token, string? expectedStorageKey = null)
    {
        lock (_gate)
        {
            if (!_tokens.TryGetValue(token, out var entry) || (expectedStorageKey is not null &&
                !string.Equals(entry.StorageKey, expectedStorageKey, StringComparison.Ordinal)))
                return null;

            _tokens.Remove(token);
            return entry.ExpiresAt <= DateTimeOffset.UtcNow ? null : entry;
        }
    }
}

public sealed record LocalPresignToken(string StorageKey, string ContentType, long MaxBytes, DateTimeOffset ExpiresAt);
