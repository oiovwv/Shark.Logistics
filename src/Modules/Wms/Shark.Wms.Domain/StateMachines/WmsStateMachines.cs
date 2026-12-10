using Shark.SharedKernel.StateMachine;
using Shark.Wms.Domain.Enums;

namespace Shark.Wms.Domain.StateMachines;

/// <summary>State machines from docs 3.8. Status fields may never be assigned directly.</summary>
public static class WmsStateMachines
{
    public static StateMachine<OutboundStatus> Outbound { get; } = BuildOutbound();

    public static StateMachine<InboundStatus> Inbound { get; } = BuildInbound();

    private static StateMachine<OutboundStatus> BuildOutbound() => new StateMachine<OutboundStatus>()
        .Allow(OutboundStatus.Accepted, OutboundStatus.Allocated, OutboundStatus.OnHold, OutboundStatus.Cancelled)
        .Allow(OutboundStatus.OnHold, OutboundStatus.Accepted, OutboundStatus.Cancelled)
        .Allow(OutboundStatus.Allocated, OutboundStatus.Picking, OutboundStatus.Cancelled)
        .Allow(OutboundStatus.Picking, OutboundStatus.Picked)
        .Allow(OutboundStatus.Picked, OutboundStatus.Packed, OutboundStatus.ShortShipped)
        .Allow(OutboundStatus.Packed, OutboundStatus.Shipped, OutboundStatus.ShortShipped);

    private static StateMachine<InboundStatus> BuildInbound() => new StateMachine<InboundStatus>()
        .Allow(InboundStatus.Submitted, InboundStatus.InTransit, InboundStatus.Cancelled)
        .Allow(InboundStatus.InTransit, InboundStatus.Arrived)
        .Allow(InboundStatus.Arrived, InboundStatus.Receiving, InboundStatus.Cancelled)
        .Allow(InboundStatus.Receiving, InboundStatus.Received)
        .Allow(InboundStatus.Received, InboundStatus.Putaway)
        .Allow(InboundStatus.Putaway, InboundStatus.Completed);
}
