namespace Shark.Platform.Application.Abstractions;

public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string password, string hash);
}

public sealed record AccessToken(string Token, DateTime ExpiresAtUtc);

public interface IJwtTokenService
{
    AccessToken CreateAccessToken(string subject, string tenantCode, bool isPlatformAdmin,
        IReadOnlyCollection<string> ownerScopes, IReadOnlyCollection<string> warehouseScopes);

    string NewRefreshToken();

    string HashRefreshToken(string refreshToken);
}

public interface IPermissionService
{
    Task<bool> HasPermissionAsync(string permissionCode, CancellationToken ct = default);

    Task EnsurePermissionAsync(string permissionCode, CancellationToken ct = default);

    Task EnsureOwnerAccessAsync(long ownerId, CancellationToken ct = default);

    Task EnsureWarehouseAccessAsync(long warehouseId, CancellationToken ct = default);

    /// <summary>Loaded at login and embedded in the JWT as owner/warehouse scope claims (A07).</summary>
    Task<DataScopeClaims> LoadScopesAsync(long userId, CancellationToken ct = default);
}

public sealed record DataScopeClaims(IReadOnlyCollection<string> OwnerIds, IReadOnlyCollection<string> WarehouseIds, bool All);

/// <summary>Writes an Outbox event in the SAME transaction as the business change (ADR-004).</summary>
public interface IOutboxWriter
{
    Task WriteAsync(string eventType, string aggregateType, string aggregateId, object payload,
        CancellationToken ct = default);
}

/// <summary>Business document numbers, e.g. OB202612090001 (docs 2.4).</summary>
public interface INumberSequence
{
    Task<string> NextAsync(string prefix, CancellationToken ct = default);
}

public interface IDictionaryCache
{
    Task<string?> GetAsync(string dictType, string dictCode, CancellationToken ct = default);

    Task SetAsync(string dictType, string dictCode, string value, CancellationToken ct = default);

    Task InvalidateAsync(string dictType, CancellationToken ct = default);
}

/// <summary>Idempotent write wrapper (docs 4.7): tenant + endpoint + key scope.</summary>
public interface IIdempotencyService
{
    Task<T> ExecuteAsync<T>(string scope, string key, object request, Func<Task<T>> handler,
        CancellationToken ct = default);
}

public interface IAuditLogger
{
    Task WriteAsync(string action, string resource, object? payload, CancellationToken ct = default);
}
