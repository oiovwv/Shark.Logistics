using Shark.Wms.Domain.Stock;

namespace Shark.Wms.Domain.Abstractions;

/// <summary>A single stock change. The ledger is the ONLY component allowed to write wms_stock_txn.</summary>
public sealed record StockChange(
    string TxnType,
    StockDimension Dimension,
    decimal QtyDelta,
    string Uom,
    string? RefDocType,
    string? RefDocNo,
    int? RefLineNo,
    string IdempotencyKey,
    DateTime? OccurredAt = null);

public sealed record StockApplyResult(long TxnId, bool AlreadyApplied, decimal OnHandAfter);

/// <summary>Allocation changes do not create stock transactions (docs 3.9 rules 2~4).</summary>
public sealed record AllocationChange(long OutboundLineId, StockDimension Dimension, decimal Qty, bool Release);

public interface IStockLedger
{
    /// <summary>Append-only transaction + snapshot projection, optimistic lock and idempotency.</summary>
    Task<StockApplyResult> ApplyAsync(StockChange change, CancellationToken ct = default);

    /// <summary>Allocate/release: adjusts allocated only, never on_hand.</summary>
    Task ChangeAllocationAsync(AllocationChange change, CancellationToken ct = default);
}
