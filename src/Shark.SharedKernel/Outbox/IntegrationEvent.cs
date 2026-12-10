using System.Text.Json;

namespace Shark.SharedKernel.Outbox;

/// <summary>
/// Canonical integration event envelope (docs 4.5). Payload keeps only the minimum fields
/// a consumer needs; consumers deduplicate by EventId.
/// </summary>
public sealed record IntegrationEventEnvelope(
    string EventId,
    string EventType,
    string EventVersion,
    DateTime OccurredAt,
    string TenantCode,
    string Source,
    string AggregateId,
    string TraceId,
    object Data);

public static class IntegrationEventJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    public static string Serialize(IntegrationEventEnvelope envelope) =>
        JsonSerializer.Serialize(envelope, Options);

    public static IntegrationEventEnvelope? Deserialize(string json) =>
        JsonSerializer.Deserialize<IntegrationEventEnvelope>(json, Options);
}
