using Shark.Platform.Application.Abstractions;
using Shark.SharedKernel.Abstractions;
using Shark.Wms.Application.Contracts;
using Shark.Wms.Domain.Stock;

namespace Shark.Wms.Application.Services;

public interface IStockQueryService
{
    Task<PagedDto<InventorySnapshotDto>> QueryAsync(InventoryQueryRequest request, CancellationToken ct = default);

    Task<PagedDto<InventorySnapshotDto>> SnapshotsAsync(int page, int pageSize, CancellationToken ct = default);
}

/// <summary>D05: inventory query with paging, owner/warehouse permission and computed available.</summary>
public sealed class StockQueryService : IStockQueryService
{
    private readonly IRepository<StockSnapshot> _snapshots;
    private readonly IMasterDataLookup _masterData;
    private readonly IPermissionService _permissions;

    public StockQueryService(IRepository<StockSnapshot> snapshots, IMasterDataLookup masterData,
        IPermissionService permissions)
    {
        _snapshots = snapshots;
        _masterData = masterData;
        _permissions = permissions;
    }

    public async Task<PagedDto<InventorySnapshotDto>> QueryAsync(InventoryQueryRequest request,
        CancellationToken ct = default)
    {
        await _permissions.EnsurePermissionAsync("wms.inventory.query", ct);
        var warehouseId = await _masterData.WarehouseIdAsync(request.WarehouseCode, ct);
        var ownerId = await _masterData.OwnerIdAsync(request.OwnerCode, ct);
        await _permissions.EnsureOwnerAccessAsync(ownerId, ct);
        await _permissions.EnsureWarehouseAccessAsync(warehouseId, ct);

        var skuId = string.IsNullOrWhiteSpace(request.SkuCode)
            ? 0
            : await _masterData.SkuIdAsync(ownerId, request.SkuCode, ct);
        var batchNo = request.BatchNo ?? string.Empty;

        var page = await _snapshots.PagedAsync(s =>
            s.WarehouseId == warehouseId && s.OwnerId == ownerId &&
            (skuId == 0 || s.SkuId == skuId) &&
            (batchNo == string.Empty || s.BatchNo == batchNo), request.Page, request.PageSize, ct);

        return ToDto(page);
    }

    public async Task<PagedDto<InventorySnapshotDto>> SnapshotsAsync(int page, int pageSize,
        CancellationToken ct = default)
    {
        await _permissions.EnsurePermissionAsync("wms.inventory.query", ct);
        return ToDto(await _snapshots.PagedAsync(s => !s.IsDeleted, page, pageSize, ct));
    }

    private static PagedDto<InventorySnapshotDto> ToDto(
        Shark.SharedKernel.Results.PagedResult<StockSnapshot> page) => new()
    {
        Page = page.Page,
        PageSize = page.PageSize,
        Total = page.Total,
        Items = page.Items.Select(s => new InventorySnapshotDto(
            s.WarehouseId, s.OwnerId, s.SkuId, s.BatchNo, s.LocationId,
            s.OnHand, s.Allocated, s.Locked, s.InTransit, StockRules.Available(s))).ToArray()
    };
}
