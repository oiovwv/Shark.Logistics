using Shark.Platform.Application.Abstractions;
using Shark.Platform.Domain.Tenant;
using Shark.SharedKernel.Abstractions;
using Shark.SharedKernel.Errors;
using Shark.SharedKernel.Tenancy;

namespace Shark.Platform.Application.Services;

/// <summary>
/// A07 and the risk table's most sensitive item: warehouse + owner double data scope.
/// A platform administrator JWT is NOT accepted on tenant business endpoints (docs 1.3.2 hard rule 4).
/// </summary>
public sealed class PermissionService : IPermissionService
{
    private readonly IRepository<SysUserRole> _userRoles;
    private readonly IRepository<SysRolePermission> _rolePermissions;
    private readonly IRepository<SysPermission> _permissions;
    private readonly IRepository<SysDataScope> _dataScopes;
    private readonly ITenantContext _tenantContext;

    public PermissionService(IRepository<SysUserRole> userRoles,
        IRepository<SysRolePermission> rolePermissions, IRepository<SysPermission> permissions,
        IRepository<SysDataScope> dataScopes, ITenantContext tenantContext)
    {
        _userRoles = userRoles;
        _rolePermissions = rolePermissions;
        _permissions = permissions;
        _dataScopes = dataScopes;
        _tenantContext = tenantContext;
    }

    public async Task<bool> HasPermissionAsync(string permissionCode, CancellationToken ct = default)
    {
        if (_tenantContext.IsPlatformAdmin || !_tenantContext.IsResolved ||
            !long.TryParse(_tenantContext.UserId, out var userId))
        {
            return false;
        }

        var roles = await _userRoles.ListAsync(r => r.UserId == userId, ct);
        if (roles.Count == 0)
        {
            return false;
        }

        var roleIds = roles.Select(r => r.RoleId).Distinct().ToHashSet();
        var rolePerms = await _rolePermissions.ListAsync(p => roleIds.Contains(p.RoleId), ct);
        if (rolePerms.Count == 0)
        {
            return false;
        }

        var permissionIds = rolePerms.Select(p => p.PermissionId).Distinct().ToHashSet();
        return await _permissions.AnyAsync(
            p => p.PermissionCode == permissionCode && permissionIds.Contains(p.Id), ct);
    }

    public async Task EnsurePermissionAsync(string permissionCode, CancellationToken ct = default)
    {
        if (!await HasPermissionAsync(permissionCode, ct))
        {
            throw AppException.Forbidden($"Missing permission '{permissionCode}'.");
        }
    }

    public Task EnsureOwnerAccessAsync(long ownerId, CancellationToken ct = default)
    {
        if (!_tenantContext.CanAccessOwner(ownerId))
        {
            throw AppException.Forbidden($"Owner {ownerId} is outside the user's data scope.");
        }

        return Task.CompletedTask;
    }

    public Task EnsureWarehouseAccessAsync(long warehouseId, CancellationToken ct = default)
    {
        var allowed = _tenantContext.AllowedWarehouseIds;
        if (allowed.Count > 0 && !allowed.Contains(warehouseId))
        {
            throw AppException.Forbidden($"Warehouse {warehouseId} is outside the user's data scope.");
        }

        return Task.CompletedTask;
    }

    public async Task<DataScopeClaims> LoadScopesAsync(long userId, CancellationToken ct = default)
    {
        var scopes = await _dataScopes.ListAsync(s => s.UserId == userId, ct);
        if (scopes.Any(s => s.ScopeType == "All"))
        {
            return new DataScopeClaims(Array.Empty<string>(), Array.Empty<string>(), true);
        }

        return new DataScopeClaims(
            scopes.Where(s => s.ScopeType == "Owner").Select(s => s.ScopeValue).Distinct().ToArray(),
            scopes.Where(s => s.ScopeType == "Warehouse").Select(s => s.ScopeValue).Distinct().ToArray(),
            false);
    }
}
