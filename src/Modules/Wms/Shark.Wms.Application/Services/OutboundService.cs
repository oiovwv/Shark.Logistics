using Shark.Platform.Application.Abstractions;
using Shark.Platform.Application.Contracts;
using Shark.SharedKernel.Abstractions;
using Shark.SharedKernel.Clock;
using Shark.SharedKernel.Errors;
using Shark.SharedKernel.Guards;
using Shark.SharedKernel.StateMachine;
using Shark.SharedKernel.Tenancy;
using Shark.Wms.Application.Contracts;
using Shark.Wms.Application.Events;
using Shark.Wms.Domain.Abstractions;
using Shark.Wms.Domain.Enums;
using Shark.Wms.Domain.Inbound;
using Shark.Wms.Domain.Outbound;
using Shark.Wms.Domain.StateMachines;
using Shark.Wms.Domain.Stock;

namespace Shark.Wms.Application.Services;

public interface IOutboundService
{
    Task<OutboundAcceptedDto> AcceptAsync(CreateOutboundOrderRequest request, string idempotencyKey,
        CancellationToken ct = default);

    Task<OutboundAcceptedDto> GetAsync(string externalOrderNo, CancellationToken ct = default);

    Task<OutboundAcceptedDto> CancelAsync(string externalOrderNo, CancelOrderRequest request,
        string idempotencyKey, CancellationToken ct = default);

    Task<OutboundAcceptedDto> HoldAsync(string externalOrderNo, string idempotencyKey,
        CancellationToken ct = default);

    Task<OutboundAcceptedDto> ReleaseAsync(string externalOrderNo, string idempotencyKey,
        CancellationToken ct = default);

    Task<OutboundAcceptedDto> AllocateAsync(string externalOrderNo, string idempotencyKey,
        CancellationToken ct = default);
}

/// <summary>
/// Phase-1 outbound scope: order acceptance, hold/release, cancellation, allocation.
/// Wave / picking / packing / shipping stay out of scope (docs 5.6) but their state machine and
/// table structure are already in place for phase 2.
/// </summary>
public sealed class OutboundService : IOutboundService
{
    private readonly IRepository<OutboundOrder> _orders;
    private readonly IRepository<OutboundOrderLine> _orderLines;
    private readonly IRepository<StockSnapshot> _snapshots;
    private readonly IRepository<DocumentStatusLog> _statusLogs;

    private readonly IStockLedger _ledger;
    private readonly IMasterDataLookup _masterData;
    private readonly INumberSequence _numbers;
    private readonly IPermissionService _permissions;
    private readonly IOutboxWriter _outbox;
    private readonly IAuditLogger _audit;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISystemClock _clock;
    private readonly ITenantContext _tenantContext;

    public OutboundService(
        IRepository<OutboundOrder> orders, IRepository<OutboundOrderLine> orderLines,
        IRepository<StockSnapshot> snapshots, IRepository<DocumentStatusLog> statusLogs,
        IStockLedger ledger, IMasterDataLookup masterData, INumberSequence numbers,
        IPermissionService permissions, IOutboxWriter outbox, IAuditLogger audit,
        IUnitOfWork unitOfWork, ISystemClock clock, ITenantContext tenantContext)
    {
        _orders = orders;
        _orderLines = orderLines;
        _snapshots = snapshots;
        _statusLogs = statusLogs;
        _ledger = ledger;
        _masterData = masterData;
        _numbers = numbers;
        _permissions = permissions;
        _outbox = outbox;
        _audit = audit;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _tenantContext = tenantContext;
    }

    public async Task<OutboundAcceptedDto> AcceptAsync(CreateOutboundOrderRequest request,
        string idempotencyKey, CancellationToken ct = default)
    {
        Guard.Ensure(OrderTypes.All.Contains(request.OrderType), $"Unsupported orderType '{request.OrderType}'.");
        var warehouseId = await _masterData.WarehouseIdAsync(request.WarehouseCode, ct);
        var ownerId = await _masterData.OwnerIdAsync(request.OwnerCode, ct);
        await _permissions.EnsureOwnerAccessAsync(ownerId, ct);
        await _permissions.EnsureWarehouseAccessAsync(warehouseId, ct);
        var projectId = await _masterData.ProjectIdAsync(ownerId, request.ProjectCode, ct);

        var existing = await _orders.FirstOrDefaultAsync(
            o => o.WarehouseId == warehouseId && o.ExternalOrderNo == request.ExternalOrderNo, ct);
        if (existing is not null)
        {
            return ToDto(existing);
        }

        var orderNo = await _numbers.NextAsync("OB", ct);
        var order = new OutboundOrder
        {
            OrderNo = orderNo,
            ExternalOrderNo = request.ExternalOrderNo,
            WarehouseId = warehouseId,
            OwnerId = ownerId,
            ProjectId = projectId,
            Channel = request.Channel,
            OrderType = request.OrderType,
            Priority = request.Priority,
            CutOffTime = request.CutOffTime?.UtcDateTime,
            SourceSystem = OrderSources.Api,
            IdempotencyKey = idempotencyKey,
            ReceiverName = request.Receiver?.Name,
            ReceiverPhone = request.Receiver?.Phone,
            ReceiverAddress = request.Receiver is null
                ? null
                : string.Join(' ', new[]
                {
                    request.Receiver.Province, request.Receiver.City, request.Receiver.District,
                    request.Receiver.Address, request.Receiver.Postcode
                }.Where(p => !string.IsNullOrWhiteSpace(p))),
            Status = StatusNames.ToCode(OutboundStatus.Accepted)
        };

        var lines = new List<OutboundOrderLine>();
        foreach (var line in request.Lines.OrderBy(l => l.LineNo))
        {
            Guard.Positive(line.Qty, $"lines[{line.LineNo}].qty");
            var skuId = await _masterData.SkuIdAsync(ownerId, line.SkuCode, ct);
            lines.Add(new OutboundOrderLine
            {
                OrderId = 0,
                LineNo = line.LineNo,
                SkuId = skuId,
                QtyOrdered = line.Qty,
                QtyAllocated = 0,
                QtyShipped = 0,
                Uom = line.Uom,
                BatchRule = line.BatchRule,
                Status = "Open"
            });
        }

        await _unitOfWork.ExecuteAsync(async () =>
        {
            await _orders.InsertAsync(order, ct);
            foreach (var line in lines)
            {
                line.OrderId = order.Id;
                await _orderLines.InsertAsync(line, ct);
            }

            await LogStatusAsync(order.OrderNo, null, order.Status, null, ct);
            await _outbox.WriteAsync(EventCatalog.OutboundAccepted, "OUTBOUND_ORDER", orderNo,
                new OutboundAcceptedData(orderNo, request.ExternalOrderNo, request.WarehouseCode,
                    request.OwnerCode, request.OrderType, order.CreateTime), ct);
            await _audit.WriteAsync("Outbound.Accept", orderNo, new { request.ExternalOrderNo }, ct);
        }, ct);

        return ToDto(order);
    }

    public async Task<OutboundAcceptedDto> GetAsync(string externalOrderNo, CancellationToken ct = default)
    {
        var order = await FindAsync(externalOrderNo, ct);
        return ToDto(order);
    }

    public async Task<OutboundAcceptedDto> CancelAsync(string externalOrderNo, CancelOrderRequest request,
        string idempotencyKey, CancellationToken ct = default)
    {
        var order = await FindAsync(externalOrderNo, ct);
        var from = StatusNames.FromCode<OutboundStatus>(order.Status);
        if (from == OutboundStatus.Cancelled)
        {
            return ToDto(order); // idempotent replay
        }

        WmsStateMachines.Outbound.Ensure(from, OutboundStatus.Cancelled, order.OrderNo);

        await _unitOfWork.ExecuteAsync(async () =>
        {
            if (from == OutboundStatus.Allocated)
            {
                foreach (var line in await _orderLines.ListAsync(l => l.OrderId == order.Id, ct))
                {
                    await _ledger.ChangeAllocationAsync(
                        new AllocationChange(line.Id, StockDimension.Of(order.WarehouseId,
                            order.OwnerId, line.SkuId, null, 0), line.QtyAllocated, true), ct);
                    line.QtyAllocated = 0;
                    await _orderLines.UpdateAsync(line, ct);
                }
            }

            await TransitionAsync(order, OutboundStatus.Cancelled, request.Reason, ct);
            await _outbox.WriteAsync(EventCatalog.OutboundCancelled, "OUTBOUND_ORDER", order.OrderNo,
                StatusChanged(order, request.Reason), ct);
        }, ct);

        return ToDto(order);
    }

    public async Task<OutboundAcceptedDto> HoldAsync(string externalOrderNo, string idempotencyKey,
        CancellationToken ct = default)
    {
        var order = await FindAsync(externalOrderNo, ct);
        var from = StatusNames.FromCode<OutboundStatus>(order.Status);
        if (from == OutboundStatus.OnHold)
        {
            return ToDto(order);
        }

        WmsStateMachines.Outbound.Ensure(from, OutboundStatus.OnHold, order.OrderNo);
        await _unitOfWork.ExecuteAsync(
            () => TransitionAsync(order, OutboundStatus.OnHold, "Held by operator", ct), ct);
        return ToDto(order);
    }

    public async Task<OutboundAcceptedDto> ReleaseAsync(string externalOrderNo, string idempotencyKey,
        CancellationToken ct = default)
    {
        var order = await FindAsync(externalOrderNo, ct);
        var from = StatusNames.FromCode<OutboundStatus>(order.Status);
        if (from == OutboundStatus.Accepted)
        {
            return ToDto(order);
        }

        if (from != OutboundStatus.OnHold)
        {
            throw new AppException(ErrorCodes.OrderLocked, "Only a held order can be released.", 423);
        }

        WmsStateMachines.Outbound.Ensure(from, OutboundStatus.Accepted, order.OrderNo);
        await _unitOfWork.ExecuteAsync(
            () => TransitionAsync(order, OutboundStatus.Accepted, "Released", ct), ct);
        return ToDto(order);
    }

    /// <summary>D02/D03: allocation never touches physical stock; it only increases allocated.</summary>
    public async Task<OutboundAcceptedDto> AllocateAsync(string externalOrderNo, string idempotencyKey,
        CancellationToken ct = default)
    {
        var order = await FindAsync(externalOrderNo, ct);
        var from = StatusNames.FromCode<OutboundStatus>(order.Status);
        if (from == OutboundStatus.Allocated)
        {
            return ToDto(order);
        }

        WmsStateMachines.Outbound.Ensure(from, OutboundStatus.Allocated, order.OrderNo);
        var lines = await _orderLines.ListAsync(l => l.OrderId == order.Id, ct);

        await _unitOfWork.ExecuteAsync(async () =>
        {
            foreach (var line in lines)
            {
                var remaining = line.QtyOrdered - line.QtyAllocated;
                if (remaining <= 0)
                {
                    continue;
                }

                var warehouseId = order.WarehouseId;
                var ownerId = order.OwnerId;
                var skuId = line.SkuId;
                var snapshots = await _snapshots.ListAsync(
                    s => s.WarehouseId == warehouseId && s.OwnerId == ownerId &&
                         s.SkuId == skuId && !s.IsDeleted, ct);

                // FEFO/FIFO approximation at phase 1: batch order; a full expiry-date rule lands with wms_batch.
                foreach (var snapshot in snapshots.OrderBy(s => s.BatchNo))
                {
                    if (remaining <= 0)
                    {
                        break;
                    }

                    var available = StockRules.Available(snapshot);
                    if (available <= 0)
                    {
                        continue;
                    }

                    var qty = Math.Min(available, remaining);
                    await _ledger.ChangeAllocationAsync(new AllocationChange(line.Id,
                        StockDimension.Of(snapshot.WarehouseId, snapshot.OwnerId, snapshot.SkuId,
                            snapshot.BatchNo, snapshot.LocationId), qty, false), ct);
                    remaining -= qty;
                    line.QtyAllocated += qty;
                }

                if (remaining > 0)
                {
                    throw AppException.InsufficientStock(
                        $"Line {line.LineNo} is short of {remaining}; use ShortShipped in phase 2.");
                }

                line.Status = "Allocated";
                await _orderLines.UpdateAsync(line, ct);
            }

            await TransitionAsync(order, OutboundStatus.Allocated, null, ct);
            await _outbox.WriteAsync(EventCatalog.OutboundAllocated, "OUTBOUND_ORDER", order.OrderNo,
                StatusChanged(order, null), ct);
        }, ct);

        return ToDto(order);
    }

    private async Task<OutboundOrder> FindAsync(string externalOrderNo, CancellationToken ct)
    {
        var order = await _orders.FirstOrDefaultAsync(
            o => o.ExternalOrderNo == externalOrderNo, ct);
        if (order is null)
        {
            throw AppException.NotFound($"Outbound order '{externalOrderNo}' not found.");
        }

        await _permissions.EnsureOwnerAccessAsync(order.OwnerId, ct);
        await _permissions.EnsureWarehouseAccessAsync(order.WarehouseId, ct);
        return order;
    }

    private async Task TransitionAsync(OutboundOrder order, OutboundStatus to, string? reason, CancellationToken ct)
    {
        var from = order.Status;
        order.Status = StatusNames.ToCode(to);
        if (!await _orders.UpdateAsync(order, ct))
        {
            throw new AppException(ErrorCodes.InvalidState, "Concurrent order update; retry.", 409);
        }

        await LogStatusAsync(order.OrderNo, from, order.Status, reason, ct);
        await _audit.WriteAsync("Outbound.Transition", order.OrderNo, new { from, to = order.Status, reason }, ct);
    }

    private async Task LogStatusAsync(string docNo, string? from, string to, string? reason, CancellationToken ct)
    {
        await _statusLogs.InsertAsync(new DocumentStatusLog
        {
            DocType = "OUTBOUND_ORDER",
            DocNo = docNo,
            FromStatus = from,
            ToStatus = to,
            Operator = _tenantContext.UserId,
            Reason = reason,
            TraceId = _tenantContext.TraceId,
            OccurredAt = _clock.UtcNow
        }, ct);
    }

    private OutboundStatusChangedData StatusChanged(OutboundOrder order, string? reason) =>
        new(order.OrderNo, order.ExternalOrderNo, order.Status, reason, _clock.UtcNow);

    private static OutboundAcceptedDto ToDto(OutboundOrder order) =>
        new(order.OrderNo, order.ExternalOrderNo, order.Status, order.CreateTime);
}
