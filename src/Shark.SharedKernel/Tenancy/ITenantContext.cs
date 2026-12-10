namespace Shark.SharedKernel.Tenancy;

/// <summary>
/// Immutable resolution result of one request (docs 1.3.2).
/// tenant_code comes ONLY from credentials (JWT claim / API Key binding / optional subdomain),
/// never from the request body.
/// </summary>
public sealed record TenantDescriptor(
    string TenantCode,
    long TenantDatabaseId,
    string? UserId,
    string TraceId,
    bool IsPlatformAdmin,
    IReadOnlyCollection<long> AllowedOwnerIds,
    IReadOnlyCollection<long> AllowedWarehouseIds);

/// <summary>Scoped request context. Never a global/static singleton.</summary>
public interface ITenantContext
{
    bool IsResolved { get; }
    string TenantCode { get; }
    long TenantDatabaseId { get; }
    string? UserId { get; }
    string TraceId { get; }
    bool IsPlatformAdmin { get; }
    IReadOnlyCollection<long> AllowedOwnerIds { get; }
    IReadOnlyCollection<long> AllowedWarehouseIds { get; }

    void Initialize(TenantDescriptor descriptor);

    void SetTraceId(string traceId);

    /// <summary>true = user may see all owners; otherwise the id must be in AllowedOwnerIds.</summary>
    bool CanAccessOwner(long ownerId);
}
