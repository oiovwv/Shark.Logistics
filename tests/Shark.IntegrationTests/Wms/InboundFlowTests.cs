using System.Text.Json;
using Shark.Platform.Application.Contracts;
using Shark.SharedKernel.Errors;
using Shark.Wms.Application.Contracts;
using Xunit;

namespace Shark.IntegrationTests.Wms;

public class InboundFlowTests
{
    private static CreateAsnRequest AsnRequest() => new()
    {
        ExternalNo = "EXT-ASN-001",
        WarehouseCode = "WH1",
        OwnerCode = "OWN1",
        Lines = new[]
        {
            new AsnLineRequest { LineNo = 1, SkuCode = "SKU-A", Qty = 10m, BatchNo = "B1" },
            new AsnLineRequest { LineNo = 2, SkuCode = "SKU-B", Qty = 5m, BatchNo = "B1" }
        }
    };

    private static CreateReceiptRequest ReceiptRequest(string asnNo) => new()
    {
        AsnNo = asnNo,
        Lines = new[]
        {
            new ReceiptLineRequest
            {
                LineNo = 1, QtyReceived = 8m, QtyAccepted = 7m, QtyRejected = 1m, BatchNo = "B1"
            },
            new ReceiptLineRequest
            {
                LineNo = 2, QtyReceived = 5m, QtyAccepted = 5m, QtyRejected = 0m, BatchNo = "B1"
            }
        }
    };

    [Fact]
    public async Task Asn_IsIdempotentByWarehouseAndExternalNumber()
    {
        var h = new WmsHarness();
        var request = AsnRequest();

        var first = await h.Inbound.CreateAsnAsync(request, "key-asn-1");
        var second = await h.Inbound.CreateAsnAsync(request, "key-asn-2");

        Assert.Equal(first.AsnNo, second.AsnNo);
        Assert.Equal("Submitted", first.Status);
        Assert.Single(h.Asns.Rows);
        Assert.Equal(2, h.AsnLines.Rows.Count);
        Assert.Equal(10m, h.AsnLines.Rows.Single(l => l.LineNo == 1).Qty);
        Assert.Equal("B1", h.AsnLines.Rows.Single(l => l.LineNo == 2).BatchNo);
        Assert.Contains(h.StatusLogs.Rows, l => l.DocType == "ASN" && l.ToStatus == "Submitted");
    }

    [Fact]
    public async Task Receive_ValidatesQuantitySplit_AndRecordsDiscrepancies()
    {
        var h = new WmsHarness();
        var asn = await h.Inbound.CreateAsnAsync(AsnRequest(), "key-asn-1");

        var bad = new CreateReceiptRequest
        {
            AsnNo = asn.AsnNo,
            Lines = new[] { new ReceiptLineRequest { LineNo = 1, QtyReceived = 8m, QtyAccepted = 7m, QtyRejected = 0m } }
        };
        var ex = await Assert.ThrowsAsync<AppException>(() => h.Inbound.ReceiveAsync(bad, "key-rcv-bad"));
        Assert.Equal(ErrorCodes.InvalidRequest, ex.Code);
        Assert.Empty(h.Receipts.Rows);

        var receipt = await h.Inbound.ReceiveAsync(ReceiptRequest(asn.AsnNo), "key-rcv-1");
        Assert.Equal("Received", receipt.Status);
        Assert.Equal(2, receipt.LineCount);
        Assert.Single(h.Receipts.Rows);
        Assert.Equal(2, h.ReceiptLines.Rows.Count);

        var discrepancies = h.Discrepancies.Rows;
        Assert.Equal(2, discrepancies.Count);
        Assert.Contains(discrepancies, d => d.DiscrepancyType == "SHORT" && d.Qty == 3m);
        Assert.Contains(discrepancies, d => d.DiscrepancyType == "DAMAGED" && d.Qty == 1m);
        Assert.All(discrepancies, d => Assert.NotEqual(0, d.ReceiptLineId));

        Assert.Equal("Received", Assert.Single(h.Asns.Rows).Status);
        Assert.Contains(h.StatusLogs.Rows, l => l.DocType == "ASN" && l.ToStatus == "Received");
    }

    [Fact]
    public async Task Receive_ReplayReturnsTheFirstReceiptAndWritesOneEvent()
    {
        var h = new WmsHarness();
        var asn = await h.Inbound.CreateAsnAsync(AsnRequest(), "key-asn-1");
        var request = ReceiptRequest(asn.AsnNo);

        var first = await h.Inbound.ReceiveAsync(request, "key-rcv-1");
        var replay = await h.Inbound.ReceiveAsync(request, "key-rcv-1");

        Assert.Equal(first.ReceiptNo, replay.ReceiptNo);
        Assert.Single(h.Receipts.Rows);
        Assert.Equal(2, h.ReceiptLines.Rows.Count);
        Assert.Single(h.Events(), e => e.EventType == EventCatalog.InboundReceived);
    }

    [Fact]
    public async Task InboundReceivedEvent_CarriesMinimalPayloadAndTraceContext()
    {
        var h = new WmsHarness();
        var asn = await h.Inbound.CreateAsnAsync(AsnRequest(), "key-asn-1");
        await h.Inbound.ReceiveAsync(ReceiptRequest(asn.AsnNo), "key-rcv-1");

        var envelope = Assert.Single(h.Events(), e => e.EventType == EventCatalog.InboundReceived);
        Assert.Equal("3PL001", envelope.TenantCode);
        Assert.Equal(h.Tenant.TraceId, envelope.TraceId);
        Assert.Equal("WMS", envelope.Source);
        Assert.Equal(asn.AsnNo, envelope.AggregateId);

        var payload = JsonSerializer.Serialize(envelope.Data);
        Assert.Contains("\"receiptNo\"", payload);
        Assert.Contains("\"lines\"", payload);
        Assert.DoesNotContain("\"isDeleted\"", payload); // never embed whole entities
    }

    [Fact]
    public async Task Putaway_PostsStockOnlyThroughLedger_AndCompletesAsn()
    {
        var h = new WmsHarness();
        var asn = await h.Inbound.CreateAsnAsync(AsnRequest(), "key-asn-1");
        var receipt = await h.Inbound.ReceiveAsync(ReceiptRequest(asn.AsnNo), "key-rcv-1");

        var excessive = new CreatePutawayRequest
        {
            ReceiptNo = receipt.ReceiptNo,
            Details = new[] { new PutawayDetailRequest { LineNo = 1, LocationId = 100, Qty = 8m } }
        };
        var ex = await Assert.ThrowsAsync<AppException>(() => h.Inbound.PutawayAsync(excessive, "key-ptw-bad"));
        Assert.Equal(ErrorCodes.InvalidRequest, ex.Code);
        Assert.Empty(h.StockTxns.Rows);

        var request = new CreatePutawayRequest
        {
            ReceiptNo = receipt.ReceiptNo,
            Details = new[]
            {
                new PutawayDetailRequest { LineNo = 1, LocationId = 100, Qty = 7m },
                new PutawayDetailRequest { LineNo = 2, LocationId = 100, Qty = 5m }
            }
        };
        var task = await h.Inbound.PutawayAsync(request, "key-ptw-1");

        Assert.Equal("Completed", task.Status);
        Assert.Equal(2, task.DetailCount);
        Assert.Equal(2, h.StockTxns.Rows.Count);
        Assert.All(h.PutawayDetails.Rows, d => Assert.Equal("Completed", d.Status));
        Assert.Equal("Completed", Assert.Single(h.Asns.Rows).Status);

        // Both lines resolve to the same dimension in the fake master-data lookup, so they accumulate.
        var snapshot = Assert.Single(h.Snapshots.Rows);
        Assert.Equal(12m, snapshot.OnHand);
        Assert.Equal(100L, snapshot.LocationId);
        Assert.Equal("B1", snapshot.BatchNo);
        Assert.All(h.StockTxns.Rows, t => Assert.Equal("Putaway", t.TxnType));
    }

    [Fact]
    public async Task Putaway_IsIdempotentPerDocumentLineAndVersion()
    {
        var h = new WmsHarness();
        var asn = await h.Inbound.CreateAsnAsync(AsnRequest(), "key-asn-1");
        var receipt = await h.Inbound.ReceiveAsync(ReceiptRequest(asn.AsnNo), "key-rcv-1");
        var request = new CreatePutawayRequest
        {
            ReceiptNo = receipt.ReceiptNo,
            Details = new[] { new PutawayDetailRequest { LineNo = 1, LocationId = 100, Qty = 7m } }
        };

        await h.Inbound.PutawayAsync(request, "key-ptw-1");
        var before = h.StockTxns.Rows.Count;

        // Replaying the same line with the same receipt version must not double-post.
        var replay = new Shark.Wms.Domain.Abstractions.StockChange(
            "Putaway", Shark.Wms.Domain.Stock.StockDimension.Of(11, 21, 41, "B1", 100),
            7m, "EA", "RECEIPT", receipt.ReceiptNo, 1,
            Shark.Wms.Domain.Stock.StockRules.BuildIdempotencyKey(
                "RECEIPT", receipt.ReceiptNo, 1, "Putaway", 0), h.Clock.UtcNow);
        var result = await h.Ledger.ApplyAsync(replay);

        Assert.True(result.AlreadyApplied);
        Assert.Equal(before, h.StockTxns.Rows.Count);
    }

    [Fact]
    public async Task Receive_UnknownAsnReturnsNotFound()
    {
        var h = new WmsHarness();
        var ex = await Assert.ThrowsAsync<AppException>(() =>
            h.Inbound.ReceiveAsync(ReceiptRequest("NO-SUCH-ASN"), "key"));
        Assert.Equal(ErrorCodes.NotFound, ex.Code);
    }
}
