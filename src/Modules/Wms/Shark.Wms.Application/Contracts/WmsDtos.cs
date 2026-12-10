using System.ComponentModel.DataAnnotations;

namespace Shark.Wms.Application.Contracts;

// ---------------- 4.5 create outbound order ----------------
public sealed class CreateOutboundOrderRequest
{
    [Required, StringLength(64)] public string ExternalOrderNo { get; init; } = string.Empty;
    [Required, StringLength(32)] public string WarehouseCode { get; init; } = string.Empty;
    [Required, StringLength(32)] public string OwnerCode { get; init; } = string.Empty;
    [StringLength(64)] public string? ProjectCode { get; init; }
    [Required] public string OrderType { get; init; } = "B2C";
    [Required] public string Channel { get; init; } = "API";
    public int Priority { get; init; } = 50;
    public DateTimeOffset? CutOffTime { get; init; }
    public ReceiverDto? Receiver { get; init; }

    [Required, MinLength(1)]
    public IReadOnlyCollection<OutboundLineRequest> Lines { get; init; } = Array.Empty<OutboundLineRequest>();

    public string? Remark { get; init; }
}

public sealed class ReceiverDto
{
    [Required] public string Name { get; init; } = string.Empty;
    [Required] public string Phone { get; init; } = string.Empty;
    public string? Province { get; init; }
    public string? City { get; init; }
    public string? District { get; init; }
    [Required] public string Address { get; init; } = string.Empty;
    public string? Postcode { get; init; }
}

public sealed class OutboundLineRequest
{
    [Range(1, int.MaxValue)] public int LineNo { get; init; }
    [Required, StringLength(64)] public string SkuCode { get; init; } = string.Empty;
    [Range(typeof(decimal), "0.0001", "79228162514264337593543950335")]
    public decimal Qty { get; init; }
    [Required] public string Uom { get; init; } = "EA";
    public string BatchRule { get; init; } = "FEFO";
}

public sealed record OutboundAcceptedDto(string WmsOrderNo, string ExternalOrderNo,
    string Status, DateTime AcceptedAt);

public sealed class CancelOrderRequest
{
    public string? Reason { get; init; }
}

// ---------------- Inbound ----------------
public sealed class CreateAsnRequest
{
    [Required, StringLength(64)] public string ExternalNo { get; init; } = string.Empty;
    [Required, StringLength(32)] public string WarehouseCode { get; init; } = string.Empty;
    [Required, StringLength(32)] public string OwnerCode { get; init; } = string.Empty;
    [StringLength(64)] public string? ProjectCode { get; init; }
    public string SourceType { get; init; } = "OMS";
    public DateTimeOffset? ExpectedArrival { get; init; }

    [Required, MinLength(1)]
    public IReadOnlyCollection<AsnLineRequest> Lines { get; init; } = Array.Empty<AsnLineRequest>();
}

public sealed class AsnLineRequest
{
    [Range(1, int.MaxValue)] public int LineNo { get; init; }
    [Required, StringLength(64)] public string SkuCode { get; init; } = string.Empty;
    public decimal Qty { get; init; }
    public string Uom { get; init; } = "EA";
    public string? BatchNo { get; init; }
    public DateTimeOffset? ExpiryDate { get; init; }
}

public sealed record AsnCreatedDto(string AsnNo, string ExternalNo, string Status);

public sealed class CreateReceiptRequest
{
    [Required] public string AsnNo { get; init; } = string.Empty;

    [Required, MinLength(1)]
    public IReadOnlyCollection<ReceiptLineRequest> Lines { get; init; } = Array.Empty<ReceiptLineRequest>();
}

public sealed class ReceiptLineRequest
{
    public int LineNo { get; init; }
    public decimal QtyReceived { get; init; }
    public decimal QtyAccepted { get; init; }
    public decimal QtyRejected { get; init; }
    public string? BatchNo { get; init; }
    public DateTimeOffset? ExpiryDate { get; init; }
}

public sealed record ReceiptCreatedDto(string ReceiptNo, string AsnNo, string Status, int LineCount);

public sealed class CreatePutawayRequest
{
    [Required] public string ReceiptNo { get; init; } = string.Empty;

    [Required, MinLength(1)]
    public IReadOnlyCollection<PutawayDetailRequest> Details { get; init; } = Array.Empty<PutawayDetailRequest>();
}

public sealed class PutawayDetailRequest
{
    public int LineNo { get; init; }
    public long LocationId { get; init; }
    public decimal Qty { get; init; }
}

public sealed record PutawayCreatedDto(string TaskNo, string ReceiptNo, string Status, int DetailCount);

// ---------------- Inventory ----------------
public sealed class InventoryQueryRequest
{
    [Required] public string OwnerCode { get; init; } = string.Empty;
    [Required] public string WarehouseCode { get; init; } = string.Empty;
    public string? SkuCode { get; init; }
    public string? BatchNo { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}

public sealed record InventorySnapshotDto(long WarehouseId, long OwnerId, long SkuId, string BatchNo,
    long LocationId, decimal OnHand, decimal Allocated, decimal Locked, decimal InTransit, decimal Available);

public sealed class PagedDto<T>
{
    public int Page { get; init; }
    public int PageSize { get; init; }
    public long Total { get; init; }
    public IReadOnlyCollection<T> Items { get; init; } = Array.Empty<T>();
}
