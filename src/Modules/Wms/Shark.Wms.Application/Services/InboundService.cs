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
using Shark.Wms.Domain.StateMachines;
using Shark.Wms.Domain.Stock;

namespace Shark.Wms.Application.Services;

public interface IInboundService
{
    Task<AsnCreatedDto> CreateAsnAsync(CreateAsnRequest request, string idempotencyKey, CancellationToken ct = default);

    Task<ReceiptCreatedDto> ReceiveAsync(CreateReceiptRequest request, string idempotencyKey, CancellationToken ct = default);

    Task<PutawayCreatedDto> PutawayAsync(CreatePutawayRequest request, string idempotencyKey, CancellationToken ct = default);
}

/// <summary>C01~C08: ASN -> receiving -> putaway, with state machine, idempotency and stock posting.</summary>
public sealed class InboundService : IInboundService
{
    private readonly IRepository<AsnHeader> _asns;
    private readonly IRepository<AsnLine> _asnLines;
    private readonly IRepository<ReceiptHeader> _receipts;
    private readonly IRepository<ReceiptLine> _receiptLines;
    private readonly IRepository<PutawayTask> _putawayTasks;
    private readonly IRepository<PutawayDetail> _putawayDetails;
    private readonly IRepository<InboundDiscrepancy> _discrepancies;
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

    public InboundService(
        IRepository<AsnHeader> asns, IRepository<AsnLine> asnLines,
        IRepository<ReceiptHeader> receipts, IRepository<ReceiptLine> receiptLines,
        IRepository<PutawayTask> putawayTasks, IRepository<PutawayDetail> putawayDetails,
        IRepository<InboundDiscrepancy> discrepancies, IRepository<DocumentStatusLog> statusLogs,
        IStockLedger ledger, IMasterDataLookup masterData, INumberSequence numbers,
        IPermissionService permissions, IOutboxWriter outbox, IAuditLogger audit,
        IUnitOfWork unitOfWork, ISystemClock clock, ITenantContext tenantContext)
    {
        _asns = asns;
        _asnLines = asnLines;
        _receipts = receipts;
        _receiptLines = receiptLines;
        _putawayTasks = putawayTasks;
        _putawayDetails = putawayDetails;
        _discrepancies = discrepancies;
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

    public async Task<AsnCreatedDto> CreateAsnAsync(CreateAsnRequest request, string idempotencyKey,
        CancellationToken ct = default)
    {
        await _permissions.EnsurePermissionAsync("wms.inbound.receive", ct);
        var warehouseId = await _masterData.WarehouseIdAsync(request.WarehouseCode, ct);
        var ownerId = await _masterData.OwnerIdAsync(request.OwnerCode, ct);
        await _permissions.EnsureOwnerAccessAsync(ownerId, ct);
        await _permissions.EnsureWarehouseAccessAsync(warehouseId, ct);
        var projectId = await _masterData.ProjectIdAsync(ownerId, request.ProjectCode, ct);

        var existing = await _asns.FirstOrDefaultAsync(
            a => a.WarehouseId == warehouseId && a.ExternalNo == request.ExternalNo, ct);
        if (existing is not null)
        {
            return new AsnCreatedDto(existing.AsnNo, existing.ExternalNo, existing.Status);
        }

        var asnNo = await _numbers.NextAsync("ASN", ct);
        var header = new AsnHeader
        {
            AsnNo = asnNo,
            ExternalNo = request.ExternalNo,
            WarehouseId = warehouseId,
            OwnerId = ownerId,
            ProjectId = projectId,
            SourceType = request.SourceType,
            ExpectedArrival = ToUtc(request.ExpectedArrival),
            Status = StatusNames.ToCode(InboundStatus.Submitted),
            IdempotencyKey = idempotencyKey
        };

        var lines = new List<AsnLine>();
        foreach (var line in request.Lines.OrderBy(l => l.LineNo))
        {
            Guard.Positive(line.Qty, $"lines[{line.LineNo}].qty");
            var skuId = await _masterData.SkuIdAsync(ownerId, line.SkuCode, ct);
            lines.Add(new AsnLine
            {
                AsnId = 0, // set after header insert
                LineNo = line.LineNo,
                SkuId = skuId,
                Qty = line.Qty,
                Uom = line.Uom,
                BatchNo = line.BatchNo ?? string.Empty,
                ExpiryDate = ToUtc(line.ExpiryDate),
                QtyReceived = 0,
                Status = "Open"
            });
        }

        await _unitOfWork.ExecuteAsync(async () =>
        {
            await _asns.InsertAsync(header, ct);
            foreach (var line in lines)
            {
                line.AsnId = header.Id;
                await _asnLines.InsertAsync(line, ct);
            }

            await LogStatusAsync("ASN", asnNo, null, header.Status, null, ct);
            await _audit.WriteAsync("ASN.Create", asnNo, new { request.ExternalNo, request.OwnerCode }, ct);
        }, ct);

        return new AsnCreatedDto(asnNo, request.ExternalNo, header.Status);
    }

    public async Task<ReceiptCreatedDto> ReceiveAsync(CreateReceiptRequest request, string idempotencyKey,
        CancellationToken ct = default)
    {
        await _permissions.EnsurePermissionAsync("wms.inbound.receive", ct);
        var asn = await _asns.FirstOrDefaultAsync(a => a.AsnNo == request.AsnNo, ct)
            ?? throw AppException.NotFound($"ASN '{request.AsnNo}' not found.");
        await _permissions.EnsureOwnerAccessAsync(asn.OwnerId, ct);
        await _permissions.EnsureWarehouseAccessAsync(asn.WarehouseId, ct);

        var existing = await _receipts.FirstOrDefaultAsync(r => r.IdempotencyKey == idempotencyKey, ct);
        if (existing is not null)
        {
            return new ReceiptCreatedDto(existing.ReceiptNo, asn.AsnNo, existing.Status,
                request.Lines.Count);
        }

        var asnLines = await _asnLines.ListAsync(l => l.AsnId == asn.Id, ct);
        var receiptNo = await _numbers.NextAsync("RCV", ct);
        var receipt = new ReceiptHeader
        {
            ReceiptNo = receiptNo,
            AsnId = asn.Id,
            WarehouseId = asn.WarehouseId,
            OwnerId = asn.OwnerId,
            ReceivedAt = _clock.UtcNow,
            Status = "Received",
            IdempotencyKey = idempotencyKey
        };

        var receiptLines = new List<ReceiptLine>();
        var discrepancies = new List<(int LineNo, InboundDiscrepancy Item)>();
        foreach (var line in request.Lines.OrderBy(l => l.LineNo))
        {
            Guard.NonNegative(line.QtyReceived, $"lines[{line.LineNo}].qtyReceived");
            Guard.Ensure(line.QtyAccepted + line.QtyRejected == line.QtyReceived,
                $"lines[{line.LineNo}]: qtyAccepted + qtyRejected must equal qtyReceived.");
            var asnLine = asnLines.FirstOrDefault(l => l.LineNo == line.LineNo)
                ?? throw AppException.BadRequest($"ASN line {line.LineNo} does not exist.");

            receiptLines.Add(new ReceiptLine
            {
                ReceiptId = 0,
                LineNo = line.LineNo,
                AsnLineId = asnLine.Id,
                SkuId = asnLine.SkuId,
                QtyReceived = line.QtyReceived,
                QtyAccepted = line.QtyAccepted,
                QtyRejected = line.QtyRejected,
                BatchNo = line.BatchNo ?? asnLine.BatchNo,
                ExpiryDate = ToUtc(line.ExpiryDate) ?? asnLine.ExpiryDate,
                Status = "Completed"
            });

            if (line.QtyAccepted < asnLine.Qty)
            {
                discrepancies.Add((line.LineNo,
                    NewDiscrepancy("SHORT", asnLine.Qty - line.QtyAccepted, "Short received")));
            }
            else if (line.QtyAccepted > asnLine.Qty)
            {
                discrepancies.Add((line.LineNo,
                    NewDiscrepancy("OVER", line.QtyAccepted - asnLine.Qty, "Over received")));
            }

            if (line.QtyRejected > 0)
            {
                discrepancies.Add((line.LineNo,
                    NewDiscrepancy("DAMAGED", line.QtyRejected, "Rejected on receipt")));
            }
        }

        await _unitOfWork.ExecuteAsync(async () =>
        {
            await AdvanceAsync(asn, InboundStatus.Received, ct);
            await _asns.UpdateAsync(asn, ct);
            await _receipts.InsertAsync(receipt, ct);

            foreach (var line in receiptLines)
            {
                line.ReceiptId = receipt.Id;
                await _receiptLines.InsertAsync(line, ct);
            }

            foreach (var (lineNo, discrepancy) in discrepancies)
            {
                discrepancy.ReceiptId = receipt.Id;
                discrepancy.ReceiptLineId = receiptLines.First(l => l.LineNo == lineNo).Id;
                await _discrepancies.InsertAsync(discrepancy, ct);
            }

            await LogStatusAsync("RECEIPT", receiptNo, null, receipt.Status, null, ct);
            await _outbox.WriteAsync(EventCatalog.InboundReceived, "ASN", asn.AsnNo,
                new InboundReceivedData(asn.AsnNo, receiptNo, asn.WarehouseId, asn.OwnerId,
                    receipt.ReceivedAt,
                    receiptLines.Select(l => new InboundReceivedLineData(
                        l.LineNo, l.SkuId, l.QtyAccepted, l.BatchNo)).ToArray()), ct);
            await _audit.WriteAsync("Receipt.Create", receiptNo, new { asn.AsnNo, LineCount = receiptLines.Count }, ct);
        }, ct);

        return new ReceiptCreatedDto(receiptNo, asn.AsnNo, receipt.Status, receiptLines.Count);
    }

    public async Task<PutawayCreatedDto> PutawayAsync(CreatePutawayRequest request, string idempotencyKey,
        CancellationToken ct = default)
    {
        await _permissions.EnsurePermissionAsync("wms.inbound.putaway", ct);
        var receipt = await _receipts.FirstOrDefaultAsync(r => r.ReceiptNo == request.ReceiptNo, ct)
            ?? throw AppException.NotFound($"Receipt '{request.ReceiptNo}' not found.");
        await _permissions.EnsureOwnerAccessAsync(receipt.OwnerId, ct);
        await _permissions.EnsureWarehouseAccessAsync(receipt.WarehouseId, ct);

        var asn = await _asns.FirstOrDefaultAsync(a => a.Id == receipt.AsnId, ct)
            ?? throw AppException.NotFound("ASN of the receipt was not found.");
        var receiptLines = await _receiptLines.ListAsync(l => l.ReceiptId == receipt.Id, ct);
        var taskNo = await _numbers.NextAsync("PTW", ct);

        var details = new List<PutawayDetail>();
        foreach (var detail in request.Details)
        {
            Guard.Positive(detail.Qty, $"details[{detail.LineNo}].qty");
            var line = receiptLines.FirstOrDefault(l => l.LineNo == detail.LineNo)
                       ?? throw AppException.BadRequest($"Receipt line {detail.LineNo} does not exist.");
            Guard.Ensure(detail.Qty <= line.QtyAccepted,
                $"details[{detail.LineNo}]: putaway quantity exceeds accepted quantity.");

            details.Add(new PutawayDetail
            {
                TaskId = 0,
                LineNo = detail.LineNo,
                ReceiptLineId = line.Id,
                LocationId = detail.LocationId,
                Qty = detail.Qty,
                IdempotencyKey = StockRules.BuildIdempotencyKey("RECEIPT", receipt.ReceiptNo,
                    detail.LineNo, "Putaway", receipt.Version),
                Status = "Created"
            });
        }

        await _unitOfWork.ExecuteAsync(async () =>
        {
            await AdvanceAsync(asn, InboundStatus.Completed, ct);
            await _asns.UpdateAsync(asn, ct);

            var task = new PutawayTask
            {
                TaskNo = taskNo,
                ReceiptId = receipt.Id,
                WarehouseId = receipt.WarehouseId,
                Assignee = _tenantContext.UserId,
                Status = "Completed"
            };
            await _putawayTasks.InsertAsync(task, ct);

            foreach (var detail in details)
            {
                detail.TaskId = task.Id;
                await _putawayDetails.InsertAsync(detail, ct);

                var line = receiptLines.First(l => l.Id == detail.ReceiptLineId);
                await _ledger.ApplyAsync(new StockChange(
                    StockTxnTypes.Putaway,
                    StockDimension.Of(receipt.WarehouseId, receipt.OwnerId, line.SkuId,
                        line.BatchNo, detail.LocationId),
                    detail.Qty,
                    "EA",
                    "RECEIPT",
                    receipt.ReceiptNo,
                    detail.LineNo,
                    detail.IdempotencyKey,
                    _clock.UtcNow), ct);

                detail.Status = "Completed";
                await _putawayDetails.UpdateAsync(detail, ct);
            }

            await LogStatusAsync("PUTAWAY", taskNo, null, "Completed", null, ct);
            await _audit.WriteAsync("Putaway.Create", taskNo, new { receipt.ReceiptNo, DetailCount = details.Count }, ct);
        }, ct);

        return new PutawayCreatedDto(taskNo, receipt.ReceiptNo, "Completed", details.Count);
    }

    private async Task AdvanceAsync(AsnHeader asn, InboundStatus target, CancellationToken ct)
    {
        var current = StatusNames.FromCode<InboundStatus>(asn.Status);
        InboundStatus[] path =
        {
            InboundStatus.InTransit, InboundStatus.Arrived, InboundStatus.Receiving,
            InboundStatus.Received, InboundStatus.Putaway, InboundStatus.Completed
        };

        foreach (var next in path)
        {
            if (current == target)
            {
                break;
            }

            if (WmsStateMachines.Inbound.CanTransition(current, next))
            {
                WmsStateMachines.Inbound.Ensure(current, next, asn.AsnNo);
                await LogStatusAsync("ASN", asn.AsnNo, StatusNames.ToCode(current),
                    StatusNames.ToCode(next), null, ct);
                current = next;
            }
        }

        if (current != target)
        {
            throw AppException.InvalidState(
                $"ASN {asn.AsnNo} cannot reach {target} from {asn.Status}.");
        }

        asn.Status = StatusNames.ToCode(current);
    }

    private async Task LogStatusAsync(string docType, string docNo, string? from, string to,
        string? reason, CancellationToken ct)
    {
        await _statusLogs.InsertAsync(new DocumentStatusLog
        {
            DocType = docType,
            DocNo = docNo,
            FromStatus = from,
            ToStatus = to,
            Operator = _tenantContext.UserId,
            Reason = reason,
            TraceId = _tenantContext.TraceId,
            OccurredAt = _clock.UtcNow
        }, ct);
    }

    private static InboundDiscrepancy NewDiscrepancy(string type, decimal qty, string reason) =>
        new()
        {
            DiscrepancyType = type,
            Qty = qty,
            Reason = reason,
            Status = "Open"
        };

    private static DateTime? ToUtc(DateTimeOffset? value) => value?.UtcDateTime;
}
