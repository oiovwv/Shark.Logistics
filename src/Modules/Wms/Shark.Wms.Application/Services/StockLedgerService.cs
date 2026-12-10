using Shark.SharedKernel.Abstractions;
using Shark.SharedKernel.Clock;
using Shark.SharedKernel.Errors;
using Shark.SharedKernel.Guards;
using Shark.Wms.Domain.Abstractions;
using Shark.Wms.Domain.Enums;
using Shark.Wms.Domain.Stock;

namespace Shark.Wms.Application.Services;

/// <summary>
/// D01~D03: the ONLY writer of wms_stock_txn. Append-only ledger, snapshot as a rebuildable
/// projection, allocation separated from physical stock, optimistic lock, idempotency key.
/// Transaction boundary belongs to the calling application service (no nested transactions).
/// </summary>
public sealed class StockLedgerService : IStockLedger
{
    private readonly IRepository<StockTxn> _transactions;
    private readonly IRepository<StockSnapshot> _snapshots;
    private readonly IRepository<StockAllocation> _allocations;
    private readonly ISystemClock _clock;

    public StockLedgerService(IRepository<StockTxn> transactions, IRepository<StockSnapshot> snapshots,
        IRepository<StockAllocation> allocations, ISystemClock clock)
    {
        _transactions = transactions;
        _snapshots = snapshots;
        _allocations = allocations;
        _clock = clock;
    }

    public async Task<StockApplyResult> ApplyAsync(StockChange change, CancellationToken ct = default)
    {
        Guard.NotEmpty(change.TxnType, nameof(change.TxnType));
        Guard.NotEmpty(change.IdempotencyKey, nameof(change.IdempotencyKey));
        Guard.Ensure(change.QtyDelta != 0, "Stock quantity delta must not be zero.");

        // Rule 7: replaying the same key must never double-post.
        var existing = await _transactions.FirstOrDefaultAsync(
            t => t.IdempotencyKey == change.IdempotencyKey, ct);
        if (existing is not null)
        {
            var current = await FindSnapshotAsync(change.Dimension, ct);
            return new StockApplyResult(existing.Id, true, current?.OnHand ?? 0m);
        }

        var snapshot = await FindSnapshotAsync(change.Dimension, ct) ?? NewSnapshot(change.Dimension);
        var onHandAfter = snapshot.OnHand + change.QtyDelta;
        StockRules.EnsureNoNegativeOnHand(onHandAfter);

        // Rule 3: shipping consumes the allocation as well as the physical stock.
        if (change.TxnType is StockTxnTypes.OutboundShip or StockTxnTypes.TransferOut)
        {
            snapshot.Allocated = Math.Max(0, snapshot.Allocated + change.QtyDelta);
        }

        var transaction = new StockTxn
        {
            TxnNo = $"TXN{_clock.UtcNow:yyyyMMdd}{Guid.NewGuid():N}"[..28],
            TxnType = change.TxnType,
            WarehouseId = change.Dimension.WarehouseId,
            OwnerId = change.Dimension.OwnerId,
            SkuId = change.Dimension.SkuId,
            BatchNo = change.Dimension.BatchNo,
            LocationId = change.Dimension.LocationId,
            QtyDelta = change.QtyDelta,
            Uom = change.Uom,
            RefDocType = change.RefDocType,
            RefDocNo = change.RefDocNo,
            RefLineNo = change.RefLineNo,
            IdempotencyKey = change.IdempotencyKey,
            OccurredAt = change.OccurredAt ?? _clock.UtcNow
        };

        await _transactions.InsertAsync(transaction, ct); // append-only, never updated/deleted
        snapshot.OnHand = onHandAfter;

        if (snapshot.Id == 0)
        {
            await _snapshots.InsertAsync(snapshot, ct);
        }
        else if (!await _snapshots.UpdateAsync(snapshot, ct))
        {
            throw new AppException(ErrorCodes.InvalidState,
                "Stock snapshot was modified concurrently; retry the request.", 409);
        }

        return new StockApplyResult(transaction.Id, false, onHandAfter);
    }

    public async Task ChangeAllocationAsync(AllocationChange change, CancellationToken ct = default)
    {
        // Release is scoped by outbound line id, so Qty is irrelevant (and may be zero).
        if (change.Release)
        {
            await ReleaseAsync(change.OutboundLineId, ct);
            return;
        }

        Guard.Positive(change.Qty, nameof(change.Qty));
        await AllocateAsync(change, ct);
    }

    private async Task AllocateAsync(AllocationChange change, CancellationToken ct)
    {
        var snapshot = await FindSnapshotAsync(change.Dimension, ct)
            ?? throw AppException.InsufficientStock("No stock snapshot exists for this dimension.");
        StockRules.EnsureAvailable(snapshot, change.Qty);

        var lineId = change.OutboundLineId;
        var d = change.Dimension;
        if (await _allocations.AnyAsync(a => a.OutboundLineId == lineId &&
                                            a.WarehouseId == d.WarehouseId &&
                                            a.OwnerId == d.OwnerId &&
                                            a.SkuId == d.SkuId &&
                                            a.BatchNo == d.BatchNo &&
                                            a.LocationId == d.LocationId &&
                                            a.Status == "Active", ct))
        {
            return; // idempotent replay
        }

        var allocation = new StockAllocation
        {
            OutboundLineId = lineId,
            WarehouseId = d.WarehouseId,
            OwnerId = d.OwnerId,
            SkuId = d.SkuId,
            BatchNo = d.BatchNo,
            LocationId = d.LocationId,
            Qty = change.Qty,
            Status = "Active"
        };
        await _allocations.InsertAsync(allocation, ct);

        // Rule 2: allocation increases allocated only; physical on_hand is untouched.
        snapshot.Allocated += change.Qty;
        if (!await _snapshots.UpdateAsync(snapshot, ct))
        {
            throw new AppException(ErrorCodes.InvalidState, "Concurrent allocation conflict; retry.", 409);
        }
    }

    private async Task ReleaseAsync(long outboundLineId, CancellationToken ct)
    {
        var active = await _allocations.ListAsync(
            a => a.OutboundLineId == outboundLineId && a.Status == "Active", ct);

        foreach (var allocation in active)
        {
            var snapshot = await FindSnapshotAsync(new StockDimension(
                allocation.WarehouseId, allocation.OwnerId, allocation.SkuId,
                allocation.BatchNo, allocation.LocationId), ct);
            if (snapshot is not null)
            {
                snapshot.Allocated = Math.Max(0, snapshot.Allocated - allocation.Qty);
                await _snapshots.UpdateAsync(snapshot, ct);
            }

            allocation.Status = "Released";
            await _allocations.UpdateAsync(allocation, ct);
        }
    }

    private async Task<StockSnapshot?> FindSnapshotAsync(StockDimension d, CancellationToken ct)
    {
        var warehouseId = d.WarehouseId;
        var ownerId = d.OwnerId;
        var skuId = d.SkuId;
        var batchNo = d.BatchNo;
        var locationId = d.LocationId;
        return await _snapshots.FirstOrDefaultAsync(s =>
            s.WarehouseId == warehouseId && s.OwnerId == ownerId && s.SkuId == skuId &&
            s.BatchNo == batchNo && s.LocationId == locationId, ct);
    }

    private static StockSnapshot NewSnapshot(StockDimension d) => new()
    {
        WarehouseId = d.WarehouseId,
        OwnerId = d.OwnerId,
        SkuId = d.SkuId,
        BatchNo = d.BatchNo,
        LocationId = d.LocationId,
        OnHand = 0,
        Allocated = 0,
        Locked = 0,
        InTransit = 0,
        Version = 0
    };
}
