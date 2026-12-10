namespace Shark.Wms.Domain.Enums;

/// <summary>Public status codes are the enum member names (docs 2.4): never return numeric states.</summary>
public enum OutboundStatus
{
    Accepted, OnHold, Allocated, Picking, Picked, Packed, Shipped, ShortShipped, Cancelled
}

public enum InboundStatus
{
    Submitted, InTransit, Arrived, Receiving, Received, Putaway, Completed, Cancelled
}

public static class StockTxnTypes
{
    public const string InboundReceipt = "InboundReceipt";
    public const string Putaway = "Putaway";
    public const string OutboundShip = "OutboundShip";
    public const string ReturnIn = "ReturnIn";
    public const string Adjustment = "Adjustment";
    public const string TransferIn = "TransferIn";
    public const string TransferOut = "TransferOut";
    public const string CountGain = "CountGain";
    public const string CountLoss = "CountLoss";
}

public static class OrderTypes
{
    public const string B2C = "B2C";
    public const string B2B = "B2B";
    public const string B2B2C = "B2B2C";
    public const string Return = "RETURN";
    public const string Transfer = "TRANSFER";
    public const string Vas = "VAS";

    public static readonly IReadOnlyCollection<string> All = new[] { B2C, B2B, B2B2C, Return, Transfer, Vas };
}

public static class Channels
{
    public const string Tmall = "TMALL";
    public const string Jd = "JD";
    public const string Douyin = "DOUYIN";
    public const string Erp = "ERP";
    public const string Api = "API";
}

public static class OrderSources
{
    public const string Oms = "OMS";
    public const string Erp = "ERP";
    public const string Manual = "MANUAL";
    public const string Api = "API";
}
