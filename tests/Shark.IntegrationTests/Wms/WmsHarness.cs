using Shark.Platform.Application.Abstractions;
using Shark.Platform.Application.Services;
using Shark.Platform.Domain.Integration;
using Shark.SharedKernel.Abstractions;
using Shark.SharedKernel.Outbox;
using Shark.Testing.Fakes;
using Shark.Wms.Application.Services;
using Shark.Wms.Domain.Abstractions;
using Shark.Wms.Domain.Inbound;
using Shark.Wms.Domain.Outbound;
using Shark.Wms.Domain.Stock;

namespace Shark.IntegrationTests.Wms;

/// <summary>
/// Full application-layer graph with in-memory repositories. No container, no ORM:
/// this exercises the real state machines, ledger, services, outbox and permission ports.
/// </summary>
public sealed class WmsHarness
{
    public FixedClock Clock { get; } = new();
    public FakeTenantContext Tenant { get; } = new();
    public ImmediateUnitOfWork UnitOfWork { get; } = new();
    public SequentialNumbers Numbers { get; } = new();
    public AlwaysAllowedPermissions Permissions { get; } = new();
    public FakeMasterDataLookup MasterData { get; } = new();
    public NoopAudit Audit { get; } = new();
    public InMemoryRepository<OutboxEvent> OutboxEvents { get; } = new();
    public IOutboxWriter Outbox { get; }

    public InMemoryRepository<StockTxn> StockTxns { get; } = new();
    public InMemoryRepository<StockSnapshot> Snapshots { get; } = new();
    public InMemoryRepository<StockAllocation> Allocations { get; } = new();

    public InMemoryRepository<AsnHeader> Asns { get; } = new();
    public InMemoryRepository<AsnLine> AsnLines { get; } = new();
    public InMemoryRepository<ReceiptHeader> Receipts { get; } = new();
    public InMemoryRepository<ReceiptLine> ReceiptLines { get; } = new();
    public InMemoryRepository<PutawayTask> PutawayTasks { get; } = new();
    public InMemoryRepository<PutawayDetail> PutawayDetails { get; } = new();
    public InMemoryRepository<InboundDiscrepancy> Discrepancies { get; } = new();
    public InMemoryRepository<DocumentStatusLog> StatusLogs { get; } = new();

    public InMemoryRepository<OutboundOrder> Orders { get; } = new();
    public InMemoryRepository<OutboundOrderLine> OrderLines { get; } = new();

    public StockLedgerService Ledger { get; }
    public InboundService Inbound { get; }
    public OutboundService OutboundOrders { get; }
    public StockQueryService Queries { get; }
    public IdempotencyService Idempotency { get; }

    public WmsHarness()
    {
        Outbox = new OutboxService(OutboxEvents, Tenant, Clock);
        Ledger = new StockLedgerService(StockTxns, Snapshots, Allocations, Clock);
        Idempotency = new IdempotencyService(new InMemoryIdempotencyStore(Clock), Tenant);

        Inbound = new InboundService(
            Asns, AsnLines, Receipts, ReceiptLines, PutawayTasks, PutawayDetails,
            Discrepancies, StatusLogs, Ledger, MasterData, Numbers, Permissions,
            Outbox, Audit, UnitOfWork, Clock, Tenant);

        OutboundOrders = new OutboundService(
            Orders, OrderLines, Snapshots, StatusLogs, Ledger, MasterData, Numbers,
            Permissions, Outbox, Audit, UnitOfWork, Clock, Tenant);

        Queries = new StockQueryService(Snapshots, MasterData, Permissions);
    }

    public IReadOnlyList<IntegrationEventEnvelope> Events() =>
        OutboxEvents.Rows.Select(row => IntegrationEventJson.Deserialize(row.Payload)!).ToList();

    /// <summary>Posts stock directly through the only legal write path.</summary>
    public Task PostStockAsync(decimal qty, long locationId = 100, string batchNo = "") =>
        Ledger.ApplyAsync(new StockChange(
            "Putaway",
            new StockDimension(11, 21, 41, batchNo, locationId),
            qty,
            "EA",
            "RECEIPT",
            "SEED-" + qty,
            1,
            "SEED:" + qty + ":" + locationId + ":" + batchNo,
            Clock.UtcNow));
}
