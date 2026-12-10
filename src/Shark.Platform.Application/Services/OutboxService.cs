using Shark.Platform.Application.Abstractions;
using Shark.Platform.Domain.Integration;
using Shark.SharedKernel.Abstractions;
using Shark.SharedKernel.Clock;
using Shark.SharedKernel.Outbox;
using Shark.SharedKernel.Tenancy;

namespace Shark.Platform.Application.Services;

/// <summary>
/// ADR-004: the event is inserted in the same request-level transaction as the business change;
/// Shark.OutboxDispatcher delivers it at-least-once. Never publish directly from a handler.
/// </summary>
public sealed class OutboxService : IOutboxWriter
{
    private readonly IRepository<OutboxEvent> _events;
    private readonly ITenantContext _tenantContext;
    private readonly ISystemClock _clock;

    public OutboxService(IRepository<OutboxEvent> events, ITenantContext tenantContext, ISystemClock clock)
    {
        _events = events;
        _tenantContext = tenantContext;
        _clock = clock;
    }

    public async Task WriteAsync(string eventType, string aggregateType, string aggregateId, object payload,
        CancellationToken ct = default)
    {
        var eventId = Guid.NewGuid().ToString("N");
        var source = eventType.StartsWith("tms.", StringComparison.Ordinal) ? "TMS"
            : eventType.StartsWith("oms.", StringComparison.Ordinal) ? "OMS" : "WMS";

        var envelope = new IntegrationEventEnvelope(
            eventId,
            eventType,
            "1.0",
            _clock.UtcNow,
            _tenantContext.TenantCode,
            source,
            aggregateId,
            _tenantContext.TraceId,
            payload);

        var entity = new OutboxEvent
        {
            EventId = eventId,
            EventType = eventType,
            AggregateType = aggregateType,
            AggregateId = aggregateId,
            Payload = IntegrationEventJson.Serialize(envelope),
            Status = "Pending",
            RetryCount = 0,
            NextRetryAt = _clock.UtcNow,
            TraceId = _tenantContext.TraceId
        };

        await _events.InsertAsync(entity, ct);
    }
}
