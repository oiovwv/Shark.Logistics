using Shark.SharedKernel.Errors;
using Shark.Wms.Application.Contracts;
using Xunit;

namespace Shark.IntegrationTests.Wms;

public class EndToEndIdempotencyTests
{
    private static CreateOutboundOrderRequest Request(decimal qty) => new()
    {
        ExternalOrderNo = "EXT-IDEM-001",
        WarehouseCode = "WH1",
        OwnerCode = "OWN1",
        Lines = new[] { new OutboundLineRequest { LineNo = 1, SkuCode = "SKU-A", Qty = qty } }
    };

    [Fact]
    public async Task SameKeySamePayload_ExecutesBusinessWriteOnlyOnce()
    {
        var h = new WmsHarness();
        var scope = "POST:/api/v1/wms/outbound-orders";
        var request = Request(2m);

        var first = await h.Idempotency.ExecuteAsync(scope, "idem-1", request,
            () => h.OutboundOrders.AcceptAsync(request, "idem-1"));
        var second = await h.Idempotency.ExecuteAsync(scope, "idem-1", request,
            () => h.OutboundOrders.AcceptAsync(request, "idem-1"));

        Assert.Equal(first.WmsOrderNo, second.WmsOrderNo);
        Assert.Single(h.Orders.Rows);
        Assert.Single(h.OrderLines.Rows);
        Assert.Single(h.Events());
    }

    [Fact]
    public async Task SameKeyDifferentPayload_IsAConflictAndWritesNothing()
    {
        var h = new WmsHarness();
        var scope = "POST:/api/v1/wms/outbound-orders";
        var first = Request(2m);

        await h.Idempotency.ExecuteAsync(scope, "idem-1", first,
            () => h.OutboundOrders.AcceptAsync(first, "idem-1"));

        var changed = Request(3m);
        var ex = await Assert.ThrowsAsync<AppException>(() =>
            h.Idempotency.ExecuteAsync(scope, "idem-1", changed,
                () => h.OutboundOrders.AcceptAsync(changed, "idem-1")));

        Assert.Equal(ErrorCodes.DuplicateRequest, ex.Code);
        Assert.Single(h.Orders.Rows);
    }
}
