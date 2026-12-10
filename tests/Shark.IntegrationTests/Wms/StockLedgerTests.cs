using Shark.SharedKernel.Errors;
using Shark.Wms.Domain.Abstractions;
using Shark.Wms.Domain.Enums;
using Shark.Wms.Domain.Stock;
using Xunit;

namespace Shark.IntegrationTests.Wms;

public class StockLedgerTests
{
    [Fact]
    public async Task Apply_IsAppendOnly_AndIdempotentReplayNeverDoublePosts()
    {
        var h = new WmsHarness();
        var dimension = StockDimension.Of(11, 21, 41, null, 100);
        var change = new StockChange(StockTxnTypes.Putaway, dimension, 100m, "EA",
            "RECEIPT", "RCV001", 1, "RECEIPT:RCV001:1:Putaway:0", h.Clock.UtcNow);

        var first = await h.Ledger.ApplyAsync(change);
        Assert.False(first.AlreadyApplied);
        Assert.Equal(100m, first.OnHandAfter);
        Assert.Single(h.StockTxns.Rows);

        var replay = await h.Ledger.ApplyAsync(change);
        Assert.True(replay.AlreadyApplied);
        Assert.Equal(first.TxnId, replay.TxnId);
        Assert.Single(h.StockTxns.Rows); // no second transaction
        Assert.Equal(100m, Assert.Single(h.Snapshots.Rows).OnHand);
    }

    [Fact]
    public async Task Apply_NegativeDeltaCannotDriveOnHandBelowZero()
    {
        var h = new WmsHarness();
        await h.PostStockAsync(10m);

        var ex = await Assert.ThrowsAsync<AppException>(() => h.Ledger.ApplyAsync(new StockChange(
            StockTxnTypes.OutboundShip, StockDimension.Of(11, 21, 41, null, 100),
            -11m, "EA", "OUTBOUND", "OB001", 1, "SHIP:OB001:1", h.Clock.UtcNow)));

        Assert.Equal(ErrorCodes.InsufficientStock, ex.Code);
        Assert.Single(h.StockTxns.Rows); // failed write left no ledger row
        Assert.Equal(10m, Assert.Single(h.Snapshots.Rows).OnHand);
    }

    [Fact]
    public async Task Apply_ZeroDeltaIsRejected()
    {
        var h = new WmsHarness();
        await Assert.ThrowsAsync<AppException>(() => h.Ledger.ApplyAsync(new StockChange(
            StockTxnTypes.Adjustment, StockDimension.Of(11, 21, 41, null, 100),
            0m, "EA", null, null, null, "zero")));
        Assert.Empty(h.StockTxns.Rows);
    }

    [Fact]
    public async Task DimensionsAreIsolatedByBatchAndLocation()
    {
        var h = new WmsHarness();
        await h.PostStockAsync(5m, 100, "B1");
        await h.PostStockAsync(7m, 101, "B1");
        await h.PostStockAsync(9m, 100, "B2");

        Assert.Equal(3, h.Snapshots.Rows.Count);
        Assert.Equal(3, h.StockTxns.Rows.Count);
        Assert.Equal(5m, h.Snapshots.Rows.Single(s => s.LocationId == 100 && s.BatchNo == "B1").OnHand);
    }

    [Fact]
    public async Task Allocation_ChangesAllocatedOnly_NeverOnHand()
    {
        var h = new WmsHarness();
        await h.PostStockAsync(50m);
        var dimension = StockDimension.Of(11, 21, 41, null, 100);

        await h.Ledger.ChangeAllocationAsync(new AllocationChange(9001, dimension, 20m, false));

        var snapshot = Assert.Single(h.Snapshots.Rows);
        Assert.Equal(50m, snapshot.OnHand);
        Assert.Equal(20m, snapshot.Allocated);
        Assert.Equal(30m, StockRules.Available(snapshot));
        Assert.Single(h.Allocations.Rows);
        Assert.Single(h.StockTxns.Rows); // allocation creates NO stock transaction

        // Duplicate allocation request is a no-op.
        await h.Ledger.ChangeAllocationAsync(new AllocationChange(9001, dimension, 20m, false));
        Assert.Equal(20m, Assert.Single(h.Snapshots.Rows).Allocated);
        Assert.Single(h.Allocations.Rows);

        var shortage = await Assert.ThrowsAsync<AppException>(() =>
            h.Ledger.ChangeAllocationAsync(new AllocationChange(9002, dimension, 31m, false)));
        Assert.Equal(ErrorCodes.InsufficientStock, shortage.Code);
    }

    [Fact]
    public async Task ReleaseAllocation_RestoresAvailableAndMarksRowsReleased()
    {
        var h = new WmsHarness();
        await h.PostStockAsync(50m);
        var dimension = StockDimension.Of(11, 21, 41, null, 100);
        await h.Ledger.ChangeAllocationAsync(new AllocationChange(9001, dimension, 20m, false));

        await h.Ledger.ChangeAllocationAsync(new AllocationChange(9001, dimension, 0m, true));

        var snapshot = Assert.Single(h.Snapshots.Rows);
        Assert.Equal(50m, snapshot.OnHand);
        Assert.Equal(0m, snapshot.Allocated);
        Assert.Equal("Released", Assert.Single(h.Allocations.Rows).Status);
    }

    [Fact]
    public async Task ShipmentConsumesAllocationAsWellAsPhysicalStock()
    {
        var h = new WmsHarness();
        await h.PostStockAsync(50m);
        var dimension = StockDimension.Of(11, 21, 41, null, 100);
        await h.Ledger.ChangeAllocationAsync(new AllocationChange(9001, dimension, 20m, false));

        var result = await h.Ledger.ApplyAsync(new StockChange(
            StockTxnTypes.OutboundShip, dimension, -20m, "EA",
            "OUTBOUND", "OB001", 1, "SHIP:OB001:1:0", h.Clock.UtcNow));

        Assert.Equal(30m, result.OnHandAfter);
        Assert.Equal(0m, Assert.Single(h.Snapshots.Rows).Allocated);
    }
}
