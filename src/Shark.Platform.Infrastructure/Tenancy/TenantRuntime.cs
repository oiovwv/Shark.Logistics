using Shark.Platform.Application.Abstractions;
using Shark.SharedKernel.Tenancy;

namespace Shark.Platform.Infrastructure.Tenancy;

/// <summary>Scoped. Initialized once per request by TenantResolutionMiddleware.</summary>
public sealed class TenantContext : ITenantContext
{
    private TenantDescriptor? _descriptor;
    private string _traceId = string.Empty;

    public bool IsResolved => _descriptor is not null;

    public string TenantCode => _descriptor?.TenantCode ?? string.Empty;

    public long TenantDatabaseId => _descriptor?.TenantDatabaseId ?? 0;

    public string? UserId => _descriptor?.UserId;

    public string TraceId => _descriptor?.TraceId ?? _traceId;

    public bool IsPlatformAdmin => _descriptor?.IsPlatformAdmin ?? false;

    public IReadOnlyCollection<long> AllowedOwnerIds => _descriptor?.AllowedOwnerIds ?? Array.Empty<long>();

    public IReadOnlyCollection<long> AllowedWarehouseIds => _descriptor?.AllowedWarehouseIds ?? Array.Empty<long>();

    public void Initialize(TenantDescriptor descriptor)
    {
        if (_descriptor is not null)
        {
            throw new InvalidOperationException("Tenant context is already initialized for this request.");
        }

        _descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
    }

    public void SetTraceId(string traceId)
    {
        _traceId = traceId;
        if (_descriptor is not null)
        {
            _descriptor = _descriptor with { TraceId = traceId };
        }
    }

    public bool CanAccessOwner(long ownerId) =>
        AllowedOwnerIds.Count == 0 || AllowedOwnerIds.Contains(ownerId);
}

/// <summary>Scoped holder used by the scoped ISqlSugarClient factory. Never static.</summary>
public sealed class TenantConnectionHolder : ITenantConnectionHolder
{
    public TenantConnection? Current { get; private set; }

    public void Bind(TenantConnection connection) =>
        Current = connection ?? throw new ArgumentNullException(nameof(connection));

    public void Clear() => Current = null;
}
