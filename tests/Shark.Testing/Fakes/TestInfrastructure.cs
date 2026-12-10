using System.Linq.Expressions;
using System.Text.Json;
using Shark.Platform.Application.Abstractions;
using Shark.Platform.Application.Dtos;
using Shark.SharedKernel.Abstractions;
using Shark.SharedKernel.Clock;
using Shark.SharedKernel.Idempotency;
using Shark.SharedKernel.Ids;
using Shark.SharedKernel.Primitives;
using Shark.SharedKernel.Results;
using Shark.SharedKernel.Tenancy;

namespace Shark.Testing.Fakes;

/// <summary>In-memory IRepository with row cloning, so tests behave like a database (no shared references).</summary>
public sealed class InMemoryRepository<T> : IRepository<T> where T : EntityBase, new()
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly object _gate = new();
    private readonly List<T> _rows = new();

    public IReadOnlyList<T> Rows
    {
        get { lock (_gate) { return _rows.Select(Clone).ToList(); } }
    }

    public int Count { get { lock (_gate) { return _rows.Count; } } }

    private static T Clone(T entity) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(entity, Json), Json)!;

    public Task<T?> GetByIdAsync(long id, CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_rows.Where(r => r.Id == id && !r.IsDeleted).Select(Clone).FirstOrDefault());
        }
    }

    public Task<T?> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var compiled = predicate.Compile();
            return Task.FromResult(_rows.Where(compiled).Select(Clone).FirstOrDefault());
        }
    }

    public Task<List<T>> ListAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var compiled = predicate.Compile();
            return Task.FromResult(_rows.Where(compiled).Select(Clone).ToList());
        }
    }

    public Task<PagedResult<T>> PagedAsync(Expression<Func<T, bool>> predicate, int page, int pageSize,
        CancellationToken ct = default)
    {
        lock (_gate)
        {
            var compiled = predicate.Compile();
            var matches = _rows.Where(compiled).ToList();
            return Task.FromResult(new PagedResult<T>
            {
                Page = page,
                PageSize = pageSize,
                Total = matches.Count,
                Items = matches.Skip((page - 1) * pageSize).Take(pageSize).Select(Clone).ToArray()
            });
        }
    }

    public Task<bool> AnyAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_rows.Any(predicate.Compile()));
        }
    }

    public Task<long> InsertAsync(T entity, CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (entity.Id == 0)
            {
                entity.Id = SnowflakeIdGenerator.Default.NewId();
            }

            if (entity.CreateTime == default)
            {
                entity.CreateTime = DateTime.UtcNow;
            }

            _rows.Add(Clone(entity));
            return Task.FromResult(entity.Id);
        }
    }

    public Task InsertRangeAsync(IReadOnlyCollection<T> entities, CancellationToken ct = default)
    {
        foreach (var entity in entities)
        {
            InsertAsync(entity, ct).GetAwaiter().GetResult();
        }

        return Task.CompletedTask;
    }

    public Task<bool> UpdateAsync(T entity, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var index = _rows.FindIndex(r => r.Id == entity.Id && !r.IsDeleted);
            if (index < 0)
            {
                return Task.FromResult(false);
            }

            _rows[index] = Clone(entity);
            return Task.FromResult(true);
        }
    }

    public Task SoftDeleteAsync(T entity, CancellationToken ct = default)
    {
        entity.IsDeleted = true;
        return UpdateAsync(entity, ct);
    }

    public Task<decimal> SumAsync(Expression<Func<T, bool>> predicate,
        Expression<Func<T, decimal>> selector, CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_rows.Where(predicate.Compile()).Select(selector.Compile()).Sum());
        }
    }
}

public sealed class ImmediateUnitOfWork : IUnitOfWork
{
    public Task<T> ExecuteAsync<T>(Func<Task<T>> action, CancellationToken ct = default) => action();

    public Task ExecuteAsync(Func<Task> action, CancellationToken ct = default) => action();
}

public sealed class FixedClock : ISystemClock
{
    public DateTime UtcNow { get; set; } = new(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
}

public sealed class FakeTenantContext : ITenantContext
{
    public bool IsResolved { get; set; } = true;
    public string TenantCode { get; set; } = "3PL001";
    public long TenantDatabaseId { get; set; } = 1;
    public string? UserId { get; set; } = "100";
    public string TraceId { get; set; } = "trace-test-0001";
    public bool IsPlatformAdmin { get; set; }
    public IReadOnlyCollection<long> AllowedOwnerIds { get; set; } = Array.Empty<long>();
    public IReadOnlyCollection<long> AllowedWarehouseIds { get; set; } = Array.Empty<long>();

    public void Initialize(TenantDescriptor descriptor)
    {
        TenantCode = descriptor.TenantCode;
        TenantDatabaseId = descriptor.TenantDatabaseId;
        UserId = descriptor.UserId ?? UserId;
        TraceId = string.IsNullOrEmpty(descriptor.TraceId) ? TraceId : descriptor.TraceId;
        IsPlatformAdmin = descriptor.IsPlatformAdmin;
        AllowedOwnerIds = descriptor.AllowedOwnerIds;
        AllowedWarehouseIds = descriptor.AllowedWarehouseIds;
        IsResolved = true;
    }

    public void SetTraceId(string traceId) => TraceId = traceId;

    public bool CanAccessOwner(long ownerId) => AllowedOwnerIds.Count == 0 || AllowedOwnerIds.Contains(ownerId);
}

public sealed class FakeMasterDataLookup : IMasterDataLookup
{
    public Task<long> WarehouseIdAsync(string warehouseCode, CancellationToken ct = default) =>
        Task.FromResult(11L);

    public Task<long> OwnerIdAsync(string ownerCode, CancellationToken ct = default) =>
        Task.FromResult(21L);

    public Task<long?> ProjectIdAsync(long ownerId, string? projectCode, CancellationToken ct = default) =>
        Task.FromResult<long?>(string.IsNullOrEmpty(projectCode) ? null : 31L);

    public Task<long> SkuIdAsync(long ownerId, string skuCode, CancellationToken ct = default) =>
        Task.FromResult(41L);
}

public sealed class AlwaysAllowedPermissions : IPermissionService
{
    public Task<bool> HasPermissionAsync(string permissionCode, CancellationToken ct = default) =>
        Task.FromResult(true);

    public Task EnsurePermissionAsync(string permissionCode, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task EnsureOwnerAccessAsync(long ownerId, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task EnsureWarehouseAccessAsync(long warehouseId, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task<DataScopeClaims> LoadScopesAsync(long userId, CancellationToken ct = default) =>
        Task.FromResult(new DataScopeClaims(Array.Empty<string>(), Array.Empty<string>(), true));
}

public sealed class CapturingOutbox : IOutboxWriter
{
    public List<(string EventType, object Payload)> Written { get; } = new();

    public Task WriteAsync(string eventType, string aggregateType, string aggregateId, object payload,
        CancellationToken ct = default)
    {
        Written.Add((eventType, payload));
        return Task.CompletedTask;
    }
}

public sealed class NoopAudit : IAuditLogger
{
    public Task WriteAsync(string action, string resource, object? payload, CancellationToken ct = default) =>
        Task.CompletedTask;
}

public sealed class SequentialNumbers : INumberSequence
{
    private int _value;

    public Task<string> NextAsync(string prefix, CancellationToken ct = default) =>
        Task.FromResult($"{prefix}20261209{Interlocked.Increment(ref _value):D4}");
}

public sealed class InMemoryIdempotencyStore : IIdempotencyStore
{
    private readonly Dictionary<string, IdempotencyEntry> _entries = new();
    private readonly ISystemClock _clock;

    public InMemoryIdempotencyStore(ISystemClock clock) => _clock = clock;

    private static string Key(string scope, string key) => scope + "|" + key;

    public Task<IdempotencyEntry?> GetAsync(string scope, string key, CancellationToken ct = default) =>
        Task.FromResult(_entries.TryGetValue(Key(scope, key), out var entry) ? entry : null);

    public Task<bool> ReserveAsync(string scope, string key, string requestHash, TimeSpan ttl,
        CancellationToken ct = default)
    {
        var id = Key(scope, key);
        if (_entries.TryGetValue(id, out var existing))
        {
            return Task.FromResult(existing.RequestHash == requestHash);
        }

        _entries[id] = new IdempotencyEntry(key, scope, requestHash, null, "InProgress",
            _clock.UtcNow.Add(ttl));
        return Task.FromResult(true);
    }

    public Task CompleteAsync(string scope, string key, string response, CancellationToken ct = default)
    {
        var id = Key(scope, key);
        if (_entries.TryGetValue(id, out var entry))
        {
            _entries[id] = entry with { Status = "Completed", Response = response };
        }

        return Task.CompletedTask;
    }

    public Task ReleaseAsync(string scope, string key, CancellationToken ct = default)
    {
        _entries.Remove(Key(scope, key));
        return Task.CompletedTask;
    }
}

/// <summary>Only used to construct SqlScriptMigrationRunner in the Docker smoke test.</summary>
public sealed class EmptyControlDatabase : IControlDatabase
{
    public Task<TenantInfo?> GetTenantByCodeAsync(string tenantCode, CancellationToken ct = default) =>
        Task.FromResult<TenantInfo?>(null);

    public Task<IReadOnlyList<TenantInfo>> ListActiveTenantsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<TenantInfo>>(Array.Empty<TenantInfo>());

    public Task<TenantConnection?> GetActiveConnectionAsync(string tenantCode, CancellationToken ct = default) =>
        Task.FromResult<TenantConnection?>(null);

    public Task<IReadOnlyList<TenantConnection>> ListActiveConnectionsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<TenantConnection>>(Array.Empty<TenantConnection>());

    public Task<bool> TenantCodeExistsAsync(string tenantCode, CancellationToken ct = default) =>
        Task.FromResult(false);

    public Task<long> InsertTenantAsync(TenantRegistrationRequest request, string encryptedConnection,
        string databaseName, CancellationToken ct = default) => Task.FromResult(0L);

    public Task InsertProvisionLogAsync(long? tenantId, string action, string actor, string detail,
        string? traceId, CancellationToken ct = default) => Task.CompletedTask;

    public Task<PlatformUserInfo?> GetPlatformUserAsync(string userName, CancellationToken ct = default) =>
        Task.FromResult<PlatformUserInfo?>(null);

    public Task UpdatePlatformUserLoginStateAsync(long userId, int failedCount, DateTime? lockedUntil,
        CancellationToken ct = default) => Task.CompletedTask;
}
