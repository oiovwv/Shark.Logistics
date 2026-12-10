namespace Shark.Wms.Domain.Stock;

/// <summary>Unique stock dimension: warehouse + owner + SKU + batch + location (docs 1.4 / 3.4).</summary>
public sealed record StockDimension(long WarehouseId, long OwnerId, long SkuId, string BatchNo, long LocationId)
{
    public static StockDimension Of(long warehouseId, long ownerId, long skuId, string? batchNo, long locationId) =>
        new(warehouseId, ownerId, skuId, batchNo ?? string.Empty, locationId);

    public string Key => $"{WarehouseId}:{OwnerId}:{SkuId}:{BatchNo}:{LocationId}";
}
