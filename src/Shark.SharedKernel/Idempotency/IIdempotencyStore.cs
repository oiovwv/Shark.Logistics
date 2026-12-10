namespace Shark.SharedKernel.Idempotency;

public sealed record IdempotencyEntry(
    string Key,
    string Scope,
    string RequestHash,
    string? Response,
    string Status,
    DateTime ExpireAt);

/// <summary>
/// Port for write-endpoint idempotency (docs 4.7): scope = tenant + endpoint + key.
/// Same key + same payload returns the first response; same key + different payload is a 409.
/// </summary>
public interface IIdempotencyStore
{
    Task<IdempotencyEntry?> GetAsync(string scope, string key, CancellationToken ct = default);

    /// <summary>Returns false when a different payload already owns this key.</summary>
    Task<bool> ReserveAsync(string scope, string key, string requestHash, TimeSpan ttl, CancellationToken ct = default);

    Task CompleteAsync(string scope, string key, string response, CancellationToken ct = default);

    Task ReleaseAsync(string scope, string key, CancellationToken ct = default);
}

public static class IdempotencyHash
{
    /// <summary>Stable hash of a request payload (JSON already normalised by the caller).</summary>
    public static string Compute(string canonicalJson)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(canonicalJson ?? string.Empty);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
    }
}
