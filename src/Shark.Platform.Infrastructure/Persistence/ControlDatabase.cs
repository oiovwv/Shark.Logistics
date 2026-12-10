using SqlSugar;
using Shark.Platform.Application.Abstractions;
using Shark.Platform.Application.Dtos;
using Shark.Platform.Domain.Control;
using Shark.SharedKernel.Clock;
using Shark.SharedKernel.Ids;

namespace Shark.Platform.Infrastructure.Persistence;

/// <summary>
/// Control database access (docs 1.3.1). Every cross-tenant operation goes through this class,
/// never through tenant business endpoints. Connection strings are decrypted only here.
/// </summary>
public sealed class ControlDatabase : IControlDatabase
{
    private readonly ControlDb _db;
    private readonly IConnectionStringProtector _protector;
    private readonly ISystemClock _clock;

    public ControlDatabase(ControlDb db, IConnectionStringProtector protector, ISystemClock clock)
    {
        _db = db;
        _protector = protector;
        _clock = clock;
    }

    public async Task<TenantInfo?> GetTenantByCodeAsync(string tenantCode, CancellationToken ct = default)
    {
        var rows = await _db.Client.Queryable<Tenant>()
            .Where(t => t.TenantCode == tenantCode && !t.IsDeleted)
            .ToListAsync();
        return rows.Select(ToInfo).FirstOrDefault();
    }

    public async Task<IReadOnlyList<TenantInfo>> ListActiveTenantsAsync(CancellationToken ct = default)
    {
        var rows = await _db.Client.Queryable<Tenant>()
            .Where(t => t.Status == "Active" && !t.IsDeleted)
            .ToListAsync();
        return rows.Select(ToInfo).ToArray();
    }

    public async Task<TenantConnection?> GetActiveConnectionAsync(string tenantCode, CancellationToken ct = default)
    {
        var rows = await _db.Client.Queryable<Tenant>()
            .Where(t => t.TenantCode == tenantCode && t.Status == "Active" && !t.IsDeleted)
            .ToListAsync();
        var tenant = rows.FirstOrDefault();
        if (tenant is null)
        {
            return null;
        }

        var databases = await _db.Client.Queryable<TenantDatabase>()
            .Where(d => d.TenantId == tenant.Id && d.Status == "Active" && !d.IsDeleted)
            .ToListAsync();
        var config = databases.FirstOrDefault();
        return config is null ? null : ToConnection(tenant.TenantCode, config);
    }

    public async Task<IReadOnlyList<TenantConnection>> ListActiveConnectionsAsync(CancellationToken ct = default)
    {
        var tenants = await _db.Client.Queryable<Tenant>()
            .Where(t => t.Status == "Active" && !t.IsDeleted).ToListAsync();
        var databases = await _db.Client.Queryable<TenantDatabase>()
            .Where(d => d.Status == "Active" && !d.IsDeleted).ToListAsync();

        var byTenant = databases.GroupBy(d => d.TenantId)
            .ToDictionary(g => g.Key, g => g.First());

        return tenants
            .Where(t => byTenant.ContainsKey(t.Id))
            .Select(t => ToConnection(t.TenantCode, byTenant[t.Id]))
            .ToArray();
    }

    public async Task<bool> TenantCodeExistsAsync(string tenantCode, CancellationToken ct = default) =>
        await _db.Client.Queryable<Tenant>().AnyAsync(t => t.TenantCode == tenantCode);

    public async Task<long> InsertTenantAsync(TenantRegistrationRequest request, string encryptedConnection,
        string databaseName, CancellationToken ct = default)
    {
        var now = _clock.UtcNow;
        var tenant = new Tenant
        {
            TenantCode = request.TenantCode,
            TenantName = request.TenantName,
            ContactName = request.ContactName,
            ContactPhone = request.ContactPhone,
            ProductVersion = request.ProductVersion,
            Status = "Active"
        };
        tenant.MarkCreated("platform", now);

        var database = new TenantDatabase
        {
            TenantId = tenant.Id,
            DbType = request.DbType,
            EncryptedConnection = encryptedConnection,
            DatabaseName = databaseName,
            Status = "Active",
            SchemaVersion = string.Empty
        };
        database.MarkCreated("platform", now);

        var features = request.Features.Distinct().Select(code =>
        {
            var feature = new TenantFeature { TenantId = tenant.Id, FeatureCode = code, Enabled = true };
            feature.MarkCreated("platform", now);
            return feature;
        }).ToArray();

        await _db.Client.Ado.BeginTranAsync();
        try
        {
            await _db.Client.Insertable(tenant).ExecuteCommandAsync();
            await _db.Client.Insertable(database).ExecuteCommandAsync();
            if (features.Length > 0)
            {
                await _db.Client.Insertable(features.ToList()).ExecuteCommandAsync();
            }

            await _db.Client.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Client.Ado.RollbackTranAsync();
            throw;
        }

        return database.Id;
    }

    public async Task InsertProvisionLogAsync(long? tenantId, string action, string actor, string detail,
        string? traceId, CancellationToken ct = default)
    {
        var log = new TenantProvisionLog
        {
            TenantId = tenantId,
            Action = action,
            Operator = actor,
            Detail = detail,
            OccurredAt = _clock.UtcNow,
            TraceId = traceId
        };
        log.MarkCreated("platform", _clock.UtcNow);
        await _db.Client.Insertable(log).ExecuteCommandAsync();
    }

    public async Task<PlatformUserInfo?> GetPlatformUserAsync(string userName, CancellationToken ct = default)
    {
        var rows = await _db.Client.Queryable<PlatformUser>()
            .Where(u => u.UserName == userName && !u.IsDeleted).ToListAsync();
        var user = rows.FirstOrDefault();
        return user is null
            ? null
            : new PlatformUserInfo(user.Id, user.UserName, user.PasswordHash, user.Status,
                user.FailedLoginCount, user.LockedUntil);
    }

    public async Task UpdatePlatformUserLoginStateAsync(long userId, int failedCount, DateTime? lockedUntil,
        CancellationToken ct = default)
    {
        await _db.Client.Updateable<PlatformUser>()
            .SetColumns(u => new PlatformUser { FailedLoginCount = failedCount, LockedUntil = lockedUntil })
            .Where(u => u.Id == userId)
            .ExecuteCommandAsync();
    }

    private TenantConnection ToConnection(string tenantCode, TenantDatabase config) => new(
        config.Id, tenantCode, config.DbType,
        _protector.Unprotect(config.EncryptedConnection), config.DatabaseName);

    private static TenantInfo ToInfo(Tenant tenant) =>
        new(tenant.Id, tenant.TenantCode, tenant.TenantName, tenant.Status, tenant.ProductVersion);
}
