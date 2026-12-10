using Shark.Platform.Application.Contracts;
using Shark.SharedKernel.Outbox;

namespace Shark.Wms.Application.Events;

/// <summary>Minimal event payloads (docs 4.4/4.5). Never embed whole entities.</summary>
public sealed record OutboundAcceptedData(string WmsOrderNo, string ExternalOrderNo,
    string WarehouseCode, string OwnerCode, string OrderType, DateTime AcceptedAt);

public sealed record OutboundStatusChangedData(string WmsOrderNo, string ExternalOrderNo,
    string Status, string? Reason, DateTime OccurredAt);

public sealed record InboundReceivedLineData(int LineNo, long SkuId, decimal QtyAccepted, string BatchNo);

public sealed record InboundReceivedData(string AsnNo, string ReceiptNo, long WarehouseId,
    long OwnerId, DateTime ReceivedAt, IReadOnlyCollection<InboundReceivedLineData> Lines);

public sealed record InventoryChangedData(string WarehouseCode, string OwnerCode, string SkuCode,
    decimal QtyDelta, decimal OnHandAfter, string TxnType);

public sealed record ShippedPackageData(string PackageNo, decimal Weight, decimal Volume);

public sealed record ShippedLineData(int LineNo, string SkuCode, decimal Qty);

/// <summary>Exact structure of the docs 4.5 wms.outbound.shipped event data.</summary>
public sealed record ShippedData(string ExternalOrderNo, string ShipmentNo, string CarrierCode,
    string TrackingNo, IReadOnlyCollection<ShippedPackageData> Packages,
    IReadOnlyCollection<ShippedLineData> Lines, DateTime ShippedAt);

public static class WmsEventFactory
{
    public static IntegrationEventEnvelope CreateShipped(string tenantCode, string traceId,
        DateTime occurredAt, string aggregateId, ShippedData data) => new(
        Guid.NewGuid().ToString("N"),
        EventCatalog.OutboundShipped,
        "1.0",
        occurredAt,
        tenantCode,
        "WMS",
        aggregateId,
        traceId,
        data);
}
