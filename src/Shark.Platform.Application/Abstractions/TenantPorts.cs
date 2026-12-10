using Shark.Platform.Application.Dtos;

namespace Shark.Platform.Application.Abstractions;

/// <summary>Decrypted, in-memory-only connection of one tenant business database. Never logged.</summary>
public sealed record TenantConnection(
    long TenantDatabaseId,
    string TenantCode,
    string DbType,
    string ConnectionString,
    string DatabaseName);

public sealed record TenantInfo(long Id, string Code, string Name, string Status, string ProductVersion);

public sealed record PlatformUserInfo(long Id, string UserName, string PasswordHash, string Status,
    int FailedLoginCount, DateTime? LockedUntil);

/// <summary>Reads the control database and decrypts connection strings (docs 1.3.2).</summary>
public interface ITenantDbProvider
{
    Task<TenantConnection?> ResolveAsync(string tenantCode, CancellationToken ct = default);

    Task<TenantInfo?> GetTenantAsync(string tenantCode, CancellationToken ct = default);
}

/// <summary>Scoped holder: the tenant middleware binds a connection before any Db is created.</summary>
public interface ITenantConnectionHolder
{
    TenantConnection? Current { get; }

    void Bind(TenantConnection connection);

    void Clear();
}

/// <summary>Control database port. Cross-tenant operations use this exclusively (docs 1.3.2 hard rule 4).</summary>
public interface IControlDatabase
{
    Task<TenantInfo?> GetTenantByCodeAsync(string tenantCode, CancellationToken ct = default);

    Task<IReadOnlyList<TenantInfo>> ListActiveTenantsAsync(CancellationToken ct = default);

    Task<TenantConnection?> GetActiveConnectionAsync(string tenantCode, CancellationToken ct = default);

    Task<IReadOnlyList<TenantConnection>> ListActiveConnectionsAsync(CancellationToken ct = default);

    Task<bool> TenantCodeExistsAsync(string tenantCode, CancellationToken ct = default);

    Task<long> InsertTenantAsync(TenantRegistrationRequest request, string encryptedConnection,
        string databaseName, CancellationToken ct = default);

    Task InsertProvisionLogAsync(long? tenantId, string action, string actor, string detail,
        string? traceId, CancellationToken ct = default);

    Task<PlatformUserInfo?> GetPlatformUserAsync(string userName, CancellationToken ct = default);

    Task UpdatePlatformUserLoginStateAsync(long userId, int failedCount, DateTime? lockedUntil, CancellationToken ct = default);
}

/// <summary>Encrypts/decrypts connection strings stored in plt_tenant_database.</summary>
public interface IConnectionStringProtector
{
    string Protect(string plain);

    string Unprotect(string cipher);
}

/// <summary>
/// Versioned migration runner (docs 1.3.4 / A04). DbUp-style: ordered .sql scripts in db/control
/// and db/tenant, journal table per database, checksum recorded, no runtime CodeFirst.
/// </summary>
public interface IMigrationRunner
{
    Task<MigrationReport> RunControlAsync(string? scriptsRoot = null, CancellationToken ct = default);

    Task<MigrationReport> RunTenantAsync(TenantConnection tenant, string? scriptsRoot = null, CancellationToken ct = default);

    Task<IReadOnlyList<MigrationReport>> RunAllTenantsAsync(string? scriptsRoot = null, CancellationToken ct = default);

    Task<IReadOnlyList<string>> GetAppliedScriptsAsync(string connectionString, bool control, CancellationToken ct = default);
}

public sealed record MigrationReport(string Target, IReadOnlyList<string> Applied, IReadOnlyList<string> Skipped);
