using Shark.Platform.Application.Abstractions;

namespace Shark.Platform.Infrastructure.Tenancy;

/// <summary>
/// Tenant resolution is credential-driven (docs 1.3.2): JWT claim / API Key binding / subdomain.
/// The caller passes an already-authenticated tenantCode; this class only looks up the connection.
/// Production note: add an IMemoryCache with short TTL here to avoid hitting the control DB per request.
/// </summary>
public sealed class TenantDbProvider : ITenantDbProvider
{
    private readonly IControlDatabase _control;

    public TenantDbProvider(IControlDatabase control) => _control = control;

    public Task<TenantConnection?> ResolveAsync(string tenantCode, CancellationToken ct = default) =>
        _control.GetActiveConnectionAsync(tenantCode, ct);

    public Task<TenantInfo?> GetTenantAsync(string tenantCode, CancellationToken ct = default) =>
        _control.GetTenantByCodeAsync(tenantCode, ct);
}
