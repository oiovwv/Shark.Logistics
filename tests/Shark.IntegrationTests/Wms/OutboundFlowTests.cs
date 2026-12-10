using Shark.Platform.Application.Contracts;
using Shark.SharedKernel.Errors;
using Shark.Wms.Application.Contracts;
using Xunit;

namespace Shark.IntegrationTests.Wms;

public class OutboundFlowTests
{
    private static CreateOutboundOrderRequest OrderRequest(decimal qty = 3m,
        string externalNo = "EXT-OB-001", string orderType = "B2C") => new()
    {
        ExternalOrderNo = externalNo,
        WarehouseCode = "WH1",
        OwnerCode = "OWN1",
        OrderType = orderType,
        Channel = "API",
        Receiver = new ReceiverDto
        {
            Name = "张三",
            Phone = "13800000000",
            Province = "上海市",
            City = "上海市",
            Address = "某路 1 号"
        },
        Lines = new[]
        {
            new OutboundLineRequest { LineNo = 1, SkuCode = "SKU-A", Qty = qty, Uom = "EA" }
        }
    };

    [Fact]
    public async Task Accept_IsIdempotentAndPublishesOneAcceptedEvent()
    {
        var h = new WmsHarness();
        var request = OrderRequest();

        var first = await h.OutboundOrders.AcceptAsync(request, "key-1");
        var replay = await h.OutboundOrders.AcceptAsync(request, "key-2");

        Assert.Equal(first.WmsOrderNo, replay.WmsOrderNo);
        Assert.Equal("Accepted", first.Status);
        Assert.Single(h.Orders.Rows);
        Assert.Single(h.OrderLines.Rows);
        Assert.Equal("上海市 上海市 某路 1 号", Assert.Single(h.Orders.Rows).ReceiverAddress);
        Assert.Single(h.Events(), e => e.EventType == EventCatalog.OutboundAccepted);
        Assert.Contains(h.StatusLogs.Rows, l => l.DocType == "OUTBOUND_ORDER" && l.ToStatus == "Accepted");
    }

    [Fact]
    public async Task UnsupportedOrderTypeIsRejected()
    {
        var h = new WmsHarness();
        var request = OrderRequest(orderType: "UNKNOWN");

        var ex = await Assert.ThrowsAsync<AppException>(() => h.OutboundOrders.AcceptAsync(request, "key"));
        Assert.Equal(ErrorCodes.InvalidRequest, ex.Code);
        Assert.Empty(h.Orders.Rows);
    }

    [Fact]
    public async Task HoldReleaseAndCancelFollowTheStateMachine()
    {
        var h = new WmsHarness();
        await h.OutboundOrders.AcceptAsync(OrderRequest(), "key-1");

        Assert.Equal("OnHold", (await h.OutboundOrders.HoldAsync("EXT-OB-001", "k-hold")).Status);
        Assert.Equal("Accepted", (await h.OutboundOrders.ReleaseAsync("EXT-OB-001", "k-release")).Status);
        Assert.Equal("Accepted", (await h.OutboundOrders.ReleaseAsync("EXT-OB-001", "k-release-2")).Status);

        Assert.Equal("Cancelled", (await h.OutboundOrders.CancelAsync("EXT-OB-001",
            new CancelOrderRequest { Reason = "customer" }, "k-cancel")).Status);
        Assert.Equal("Cancelled", (await h.OutboundOrders.CancelAsync("EXT-OB-001",
            new CancelOrderRequest(), "k-cancel")).Status);

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            h.OutboundOrders.HoldAsync("EXT-OB-001", "k-hold-2"));
        Assert.Equal(ErrorCodes.InvalidState, ex.Code);
        Assert.Single(h.Orders.Rows);
    }

    [Fact]
    public async Task Allocate_ConsumesAvailableWithoutTouchingPhysicalStock()
    {
        var h = new WmsHarness();
        await h.PostStockAsync(100m);
        await h.OutboundOrders.AcceptAsync(OrderRequest(30m), "key-1");

        var dto = await h.OutboundOrders.AllocateAsync("EXT-OB-001", "k-alloc");

        Assert.Equal("Allocated", dto.Status);
        var line = Assert.Single(h.OrderLines.Rows);
        Assert.Equal(30m, line.QtyAllocated);
        Assert.Equal("Allocated", line.Status);

        var snapshot = Assert.Single(h.Snapshots.Rows);
        Assert.Equal(100m, snapshot.OnHand);       // physical stock untouched
        Assert.Equal(30m, snapshot.Allocated);
        Assert.Equal(70m, Shark.Wms.Domain.Stock.StockRules.Available(snapshot));
        Assert.Single(h.Allocations.Rows);
        Assert.Single(h.StockTxns.Rows);           // allocation writes no ledger row
        Assert.Single(h.Events(), e => e.EventType == EventCatalog.OutboundAllocated);
    }

    [Fact]
    public async Task Allocate_ShortageFailsWithInsufficientStock()
    {
        var h = new WmsHarness();
        await h.PostStockAsync(5m);
        await h.OutboundOrders.AcceptAsync(OrderRequest(30m), "key-1");

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            h.OutboundOrders.AllocateAsync("EXT-OB-001", "k-alloc"));
        Assert.Equal(ErrorCodes.InsufficientStock, ex.Code);
    }

    [Fact]
    public async Task CancelAllocatedOrder_ReleasesTheAllocation()
    {
        var h = new WmsHarness();
        await h.PostStockAsync(100m);
        await h.OutboundOrders.AcceptAsync(OrderRequest(30m), "key-1");
        await h.OutboundOrders.AllocateAsync("EXT-OB-001", "k-alloc");

        var dto = await h.OutboundOrders.CancelAsync("EXT-OB-001", new CancelOrderRequest(), "k-cancel");

        Assert.Equal("Cancelled", dto.Status);
        Assert.Equal(0m, Assert.Single(h.Snapshots.Rows).Allocated);
        Assert.Equal(100m, Assert.Single(h.Snapshots.Rows).OnHand);
        Assert.Equal(0m, Assert.Single(h.OrderLines.Rows).QtyAllocated);
        Assert.Equal("Released", Assert.Single(h.Allocations.Rows).Status);
    }

    [Fact]
    public async Task Get_UnknownExternalOrderNoReturnsNotFound()
    {
        var h = new WmsHarness();
        var ex = await Assert.ThrowsAsync<AppException>(() => h.OutboundOrders.GetAsync("NO-SUCH"));
        Assert.Equal(ErrorCodes.NotFound, ex.Code);
    }

    [Fact]
    public async Task Query_ComputesAvailableAndPaginates()
    {
        var h = new WmsHarness();
        await h.PostStockAsync(100m, 100);
        await h.PostStockAsync(40m, 101);
        await h.Ledger.ChangeAllocationAsync(new Shark.Wms.Domain.Abstractions.AllocationChange(
            9001, Shark.Wms.Domain.Stock.StockDimension.Of(11, 21, 41, null, 100), 20m, false));

        var page = await h.Queries.QueryAsync(new InventoryQueryRequest
        {
            OwnerCode = "OWN1",
            WarehouseCode = "WH1",
            Page = 1,
            PageSize = 1
        });

        Assert.Equal(1, page.Page);
        Assert.Equal(1, page.PageSize);
        Assert.Equal(2, page.Total);
        Assert.Single(page.Items);

        var all = await h.Queries.SnapshotsAsync(1, 20);
        Assert.Equal(2, all.Items.Count);
        Assert.Equal(80m, all.Items.Single(i => i.LocationId == 100).Available);
        Assert.Equal(40m, all.Items.Single(i => i.LocationId == 101).Available);
        Assert.All(all.Items, i => Assert.Equal(i.OnHand - i.Allocated - i.Locked, i.Available));
    }
}
