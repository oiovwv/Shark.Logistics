using System.Text.Json;
using Shark.Platform.Application.Abstractions;
using Shark.SharedKernel.Errors;
using Shark.SharedKernel.Guards;
using Shark.SharedKernel.Idempotency;
using Shark.SharedKernel.Tenancy;

namespace Shark.Platform.Application.Services;

/// <summary>
/// Docs 4.7: scope = tenant + endpoint + Idempotency-Key.
/// Same key + same payload replays the first response (including its traceId when the caller stores it);
/// same key + different payload returns 409 WMS-409-DUPLICATE_REQUEST.
/// </summary>
public sealed class IdempotencyService : IIdempotencyService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    private readonly IIdempotencyStore _store;
    private readonly ITenantContext _tenantContext;

    public IdempotencyService(IIdempotencyStore store, ITenantContext tenantContext)
    {
        _store = store;
        _tenantContext = tenantContext;
    }

    public async Task<T> ExecuteAsync<T>(string scope, string key, object request, Func<Task<T>> handler,
        CancellationToken ct = default)
    {
        Guard.NotEmpty(key, "Idempotency-Key");
        var fullScope = $"{(_tenantContext.IsResolved ? _tenantContext.TenantCode : "control")}:{scope}";
        var requestHash = IdempotencyHash.Compute(JsonSerializer.Serialize(request, Json));

        var existing = await _store.GetAsync(fullScope, key, ct);
        if (existing is not null)
        {
            if (!string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal))
            {
                throw AppException.Conflict(ErrorCodes.DuplicateRequest,
                    "Idempotency-Key was already used with a different request payload.");
            }

            if (existing.Status == "Completed" && existing.Response is not null)
            {
                var replay = JsonSerializer.Deserialize<T>(existing.Response, Json);
                if (replay is not null)
                {
                    return replay;
                }
            }

            throw AppException.Conflict(ErrorCodes.DuplicateRequest,
                "A request with this Idempotency-Key is still in progress. Retry later.");
        }

        if (!await _store.ReserveAsync(fullScope, key, requestHash, Retention, ct))
        {
            throw AppException.Conflict(ErrorCodes.DuplicateRequest, "Idempotency-Key conflict.");
        }

        try
        {
            var result = await handler();
            await _store.CompleteAsync(fullScope, key, JsonSerializer.Serialize(result, Json), ct);
            return result;
        }
        catch
        {
            // A failed write must not poison the key forever; the caller may retry with the same key.
            await _store.ReleaseAsync(fullScope, key, ct);
            throw;
        }
    }
}
