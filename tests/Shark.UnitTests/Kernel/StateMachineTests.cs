using Shark.SharedKernel.Errors;
using Shark.SharedKernel.StateMachine;
using Shark.Wms.Domain.Enums;
using Shark.Wms.Domain.StateMachines;
using Xunit;

namespace Shark.UnitTests.Kernel;

public class StateMachineTests
{
    [Fact]
    public void Outbound_AllowsOnlyDeclaredTransitions()
    {
        var machine = WmsStateMachines.Outbound;

        Assert.True(machine.CanTransition(OutboundStatus.Accepted, OutboundStatus.Allocated));
        Assert.True(machine.CanTransition(OutboundStatus.Accepted, OutboundStatus.OnHold));
        Assert.True(machine.CanTransition(OutboundStatus.Accepted, OutboundStatus.Cancelled));
        Assert.True(machine.CanTransition(OutboundStatus.Picked, OutboundStatus.Packed));

        Assert.False(machine.CanTransition(OutboundStatus.Accepted, OutboundStatus.Shipped));
        Assert.False(machine.CanTransition(OutboundStatus.Shipped, OutboundStatus.Cancelled));
        Assert.False(machine.CanTransition(OutboundStatus.Cancelled, OutboundStatus.Accepted));
    }

    [Fact]
    public void Outbound_TerminalStatesHaveNoNextStates()
    {
        Assert.Empty(WmsStateMachines.Outbound.NextStates(OutboundStatus.Shipped));
        Assert.Empty(WmsStateMachines.Outbound.NextStates(OutboundStatus.Cancelled));
        Assert.Empty(WmsStateMachines.Outbound.NextStates(OutboundStatus.ShortShipped));
        Assert.Equal(3, WmsStateMachines.Outbound.NextStates(OutboundStatus.Accepted).Count);
    }

    [Fact]
    public void Ensure_IllegalTransitionThrowsConflictWithStableCode()
    {
        var ex = Assert.Throws<AppException>(() =>
            WmsStateMachines.Outbound.Ensure(OutboundStatus.Shipped, OutboundStatus.Cancelled, "OB001"));

        Assert.Equal(ErrorCodes.InvalidState, ex.Code);
        Assert.Equal(409, ex.HttpStatus);
        Assert.Contains("Allowed:", ex.Message);
    }

    [Fact]
    public void Inbound_LinearPathIsExplicitAndCannotBeSkipped()
    {
        var machine = WmsStateMachines.Inbound;

        Assert.True(machine.CanTransition(InboundStatus.Submitted, InboundStatus.InTransit));
        Assert.True(machine.CanTransition(InboundStatus.Receiving, InboundStatus.Received));
        Assert.False(machine.CanTransition(InboundStatus.Submitted, InboundStatus.Received));
        Assert.False(machine.CanTransition(InboundStatus.Completed, InboundStatus.Submitted));
    }

    [Fact]
    public void StatusNames_RoundTripUsesStringCodesNotNumbers()
    {
        Assert.Equal("Accepted", StatusNames.ToCode(OutboundStatus.Accepted));
        Assert.Equal("OnHold", StatusNames.ToCode(OutboundStatus.OnHold));
        Assert.Equal(OutboundStatus.ShortShipped, StatusNames.FromCode<OutboundStatus>("ShortShipped"));

        // Status codes are case-sensitive and must never be numeric.
        var ex = Assert.Throws<AppException>(() => StatusNames.FromCode<OutboundStatus>("3"));
        Assert.Equal(ErrorCodes.InvalidRequest, ex.Code);
    }

    [Fact]
    public void CustomMachine_AllowIsAdditiveAndIdempotent()
    {
        var machine = new StateMachine<OutboundStatus>()
            .Allow(OutboundStatus.Accepted, OutboundStatus.Allocated)
            .Allow(OutboundStatus.Accepted, OutboundStatus.Allocated);

        Assert.Single(machine.NextStates(OutboundStatus.Accepted));
        machine.Ensure(OutboundStatus.Accepted, OutboundStatus.Allocated, "OB002");
    }
}
