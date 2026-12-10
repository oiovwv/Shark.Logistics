using Shark.Platform.Application.Abstractions;
using Shark.Platform.Domain.MasterData;
using Shark.SharedKernel.Abstractions;
using Shark.SharedKernel.Errors;

namespace Shark.Platform.Infrastructure.Persistence;

public sealed class MasterDataLookup : IMasterDataLookup
{
    private readonly IRepository<Warehouse> _warehouses;
    private readonly IRepository<Owner> _owners;
    private readonly IRepository<Project> _projects;
    private readonly IRepository<Sku> _skus;

    public MasterDataLookup(IRepository<Warehouse> warehouses, IRepository<Owner> owners,
        IRepository<Project> projects, IRepository<Sku> skus)
    {
        _warehouses = warehouses;
        _owners = owners;
        _projects = projects;
        _skus = skus;
    }

    public async Task<long> WarehouseIdAsync(string warehouseCode, CancellationToken ct = default)
    {
        var entity = await _warehouses.FirstOrDefaultAsync(
            w => w.WarehouseCode == warehouseCode && w.Status == "Active", ct);
        return entity?.Id ?? throw AppException.BadRequest($"Unknown warehouse '{warehouseCode}'.");
    }

    public async Task<long> OwnerIdAsync(string ownerCode, CancellationToken ct = default)
    {
        var entity = await _owners.FirstOrDefaultAsync(
            o => o.OwnerCode == ownerCode && o.Status == "Active", ct);
        return entity?.Id ?? throw AppException.BadRequest($"Unknown owner '{ownerCode}'.");
    }

    public async Task<long?> ProjectIdAsync(long ownerId, string? projectCode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(projectCode))
        {
            return null;
        }

        var entity = await _projects.FirstOrDefaultAsync(
            p => p.OwnerId == ownerId && p.ProjectCode == projectCode, ct);
        return entity?.Id ?? throw AppException.BadRequest($"Unknown project '{projectCode}' for owner {ownerId}.");
    }

    public async Task<long> SkuIdAsync(long ownerId, string skuCode, CancellationToken ct = default)
    {
        var entity = await _skus.FirstOrDefaultAsync(
            s => s.OwnerId == ownerId && s.SkuCode == skuCode, ct);
        return entity?.Id ?? throw AppException.BadRequest($"Unknown SKU '{skuCode}' for owner {ownerId}.");
    }
}
