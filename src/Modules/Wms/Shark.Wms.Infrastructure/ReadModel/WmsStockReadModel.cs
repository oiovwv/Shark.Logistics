using SqlSugar;
using Shark.Wms.Domain.Stock;

namespace Shark.Wms.Infrastructure.ReadModel;

public sealed record StockDifference(string Dimension, decimal LedgerOnHand, decimal SnapshotOnHand, decimal Delta);

public sealed record ReconciliationReport(int LedgerRows, int SnapshotRows,
    IReadOnlyCollection<StockDifference> Differences)
{
    public bool IsConsistent => Differences.Count == 0;
}

/// <summary>
/// D07: compares the append-only ledger against the snapshot projection for a time window.
/// Module-owned Infrastructure: it depends on Wms.Domain and SqlSugar only, never on another
/// module's Infrastructure (docs 2.2). The scoped ISqlSugarClient is supplied by the Host/Job DI.
/// </summary>
public sealed class WmsStockReadModel
{
    private readonly ISqlSugarClient _db;

    public WmsStockReadModel(ISqlSugarClient db) => _db = db;

    public async Task<ReconciliationReport> ReconcileAsync(DateTime fromUtc, DateTime toUtc,
        CancellationToken ct = default)
    {
        var transactions = await _db.Queryable<StockTxn>()
            .Where(t => t.OccurredAt >= fromUtc && t.OccurredAt < toUtc && !t.IsDeleted)
            .ToListAsync();
        var snapshots = await _db.Queryable<StockSnapshot>()
            .Where(s => !s.IsDeleted).ToListAsync();

        var ledger = transactions
            .GroupBy(t => Key(t.WarehouseId, t.OwnerId, t.SkuId, t.BatchNo, t.LocationId))
            .ToDictionary(g => g.Key, g => g.Sum(t => t.QtyDelta));

        var differences = new List<StockDifference>();
        foreach (var snapshot in snapshots)
        {
            var key = Key(snapshot.WarehouseId, snapshot.OwnerId, snapshot.SkuId,
                snapshot.BatchNo, snapshot.LocationId);
            var ledgerOnHand = ledger.TryGetValue(key, out var value) ? value : 0m;
            var delta = ledgerOnHand - snapshot.OnHand;
            if (Math.Abs(delta) > 0.0001m)
            {
                differences.Add(new StockDifference(key, ledgerOnHand, snapshot.OnHand, delta));
            }
        }

        return new ReconciliationReport(transactions.Count, snapshots.Count, differences);
    }

    private static string Key(long warehouseId, long ownerId, long skuId, string batchNo, long locationId) =>
        $"{warehouseId}:{ownerId}:{skuId}:{batchNo}:{locationId}";
}
