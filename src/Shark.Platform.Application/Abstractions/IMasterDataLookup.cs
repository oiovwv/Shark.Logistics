namespace Shark.Platform.Application.Abstractions;

/// <summary>
/// Cross-module read port (docs 2.2): WMS receives codes in OMS messages and resolves ids through
/// the Platform Application contract instead of querying Platform tables directly.
/// </summary>
public interface IMasterDataLookup
{
    Task<long> WarehouseIdAsync(string warehouseCode, CancellationToken ct = default);

    Task<long> OwnerIdAsync(string ownerCode, CancellationToken ct = default);

    Task<long?> ProjectIdAsync(long ownerId, string? projectCode, CancellationToken ct = default);

    Task<long> SkuIdAsync(long ownerId, string skuCode, CancellationToken ct = default);
}
