namespace Shark.Platform.Application.Contracts;

/// <summary>Frozen v1 API surface (docs 4.2 / 4.3). Verified by Shark.ContractTests.</summary>
public static class ApiRoutes
{
    public const string Base = "/api/v1";

    public const string OutboundOrders = Base + "/wms/outbound-orders";
    public const string OutboundOrderByNo = Base + "/wms/outbound-orders/{externalOrderNo}";
    public const string OutboundCancel = Base + "/wms/outbound-orders/{externalOrderNo}/cancel";
    public const string OutboundHold = Base + "/wms/outbound-orders/{externalOrderNo}/hold";
    public const string OutboundRelease = Base + "/wms/outbound-orders/{externalOrderNo}/release";
    public const string OutboundAllocate = Base + "/wms/outbound-orders/{externalOrderNo}/allocate";
    public const string Asns = Base + "/wms/asns";
    public const string Receipts = Base + "/wms/receipts";
    public const string PutawayTasks = Base + "/wms/putaway-tasks";
    public const string Returns = Base + "/wms/returns";
    public const string InventoryQuery = Base + "/wms/inventory/query";
    public const string InventorySnapshots = Base + "/wms/inventory/snapshots";
    public const string InventoryReservations = Base + "/wms/inventory/reservations";

    public const string TransportOrders = Base + "/tms/transport-orders";
    public const string TransportOrderByNo = Base + "/tms/transport-orders/{transportOrderNo}";
    public const string TransportCancel = Base + "/tms/transport-orders/{transportOrderNo}/cancel";
    public const string Tracking = Base + "/tms/tracking/{trackingNo}";
    public const string Pod = Base + "/tms/pod";

    public const string TenantProvision = Base + "/platform/tenants";
    public const string Login = Base + "/auth/login";
    public const string Refresh = Base + "/auth/refresh";
    public const string PlatformLogin = Base + "/auth/platform/login";
    public const string MasterData = Base + "/master";
}

/// <summary>Event catalogue (docs 4.4). Producers/consumers must use these exact names.</summary>
public static class EventCatalog
{
    public const string OutboundAccepted = "wms.outbound.accepted";
    public const string OutboundAllocated = "wms.outbound.allocated";
    public const string OutboundPicked = "wms.outbound.picked";
    public const string OutboundPacked = "wms.outbound.packed";
    public const string OutboundShipped = "wms.outbound.shipped";
    public const string OutboundShortShipped = "wms.outbound.short_shipped";
    public const string OutboundCancelled = "wms.outbound.cancelled";
    public const string InboundReceived = "wms.inbound.received";
    public const string InventoryChanged = "wms.inventory.changed";
    public const string ShipmentDispatched = "tms.shipment.dispatched";
    public const string ShipmentInTransit = "tms.shipment.in_transit";
    public const string ShipmentDelivered = "tms.shipment.delivered";
    public const string ShipmentException = "tms.shipment.exception";
    public const string PodUploaded = "tms.pod.uploaded";

    public static readonly IReadOnlyList<string> All = new[]
    {
        OutboundAccepted, OutboundAllocated, OutboundPicked, OutboundPacked, OutboundShipped,
        OutboundShortShipped, OutboundCancelled, InboundReceived, InventoryChanged,
        ShipmentDispatched, ShipmentInTransit, ShipmentDelivered, ShipmentException, PodUploaded
    };
}

/// <summary>
/// Single place where status translation lives (docs 4.6). Modules must NOT interpret
/// another module's status on their own.
/// </summary>
public static class StatusMapping
{
    private static readonly Dictionary<string, string> WmsToOmsMap = new(StringComparer.Ordinal)
    {
        ["Accepted"] = "Confirmed",
        ["Allocated"] = "Allocated",
        ["Picking"] = "Processing",
        ["Picked"] = "Processing",
        ["Packed"] = "Processing",
        ["Shipped"] = "Shipped",
        ["ShortShipped"] = "Shipped",
        ["Cancelled"] = "Cancelled",
        ["OnHold"] = "Exception"
    };

    private static readonly Dictionary<string, string> TmsToOmsMap = new(StringComparer.Ordinal)
    {
        ["Dispatched"] = "Shipped",
        ["InTransit"] = "Shipped",
        ["Delivered"] = "Delivered",
        ["Cancelled"] = "Cancelled",
        ["Exception"] = "Exception"
    };

    public static string WmsToOms(string wmsStatus) =>
        WmsToOmsMap.TryGetValue(wmsStatus, out var oms)
            ? oms
            : throw new KeyNotFoundException($"Unmapped WMS status '{wmsStatus}'.");

    public static string TmsToOms(string tmsStatus) =>
        TmsToOmsMap.TryGetValue(tmsStatus, out var oms)
            ? oms
            : throw new KeyNotFoundException($"Unmapped TMS status '{tmsStatus}'.");

    public static string ShippedToTms() => "Dispatched";
}

/// <summary>Error code -> HTTP status (docs 4.8). Used by the exception middleware and contract tests.</summary>
public static class ErrorCatalog
{
    public static readonly IReadOnlyDictionary<string, int> Map = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["WMS-400-INVALID_REQUEST"] = 400,
        ["WMS-401-UNAUTHORIZED"] = 401,
        ["WMS-403-FORBIDDEN"] = 403,
        ["WMS-404-ORDER_NOT_FOUND"] = 404,
        ["WMS-409-DUPLICATE_REQUEST"] = 409,
        ["WMS-409-INVALID_STATE"] = 409,
        ["WMS-422-INSUFFICIENT_STOCK"] = 422,
        ["WMS-423-ORDER_LOCKED"] = 423,
        ["WMS-429-RATE_LIMITED"] = 429,
        ["WMS-500-INTERNAL"] = 500
    };
}

/// <summary>JWT claim names shared by the token issuer and the tenant middleware.</summary>
public static class ClaimNames
{
    public const string TenantCode = "tenant_code";
    public const string PlatformAdmin = "platform_admin";
    public const string OwnerScope = "owner_scope";
    public const string WarehouseScope = "wh_scope";
}

/// <summary>Common HTTP header contract (docs 4.1).</summary>
public static class ContractHeaders
{
    public const string IdempotencyKey = "Idempotency-Key";
    public const string RequestId = "X-Request-Id";
    public const string ContractVersion = "X-Contract-Version";
    public const string TenantCode = "X-Tenant-Code";
    public const string ApiKey = "X-Api-Key";
    public const string ContractVersionValue = "1.0";
}
