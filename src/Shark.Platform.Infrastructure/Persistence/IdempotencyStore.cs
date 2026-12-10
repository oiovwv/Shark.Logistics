using Shark.Platform.Domain.Integration;
using Shark.SharedKernel.Abstractions;
using Shark.SharedKernel.Clock;
using Shark.SharedKernel.Idempotency;

namespace Shark.Platform.Infrastructure.Persistence;

public sealed class IdempotencyStore : IIdempotencyStore
{
    private readonly IRepository<IdempotencyRecord> _records;
    private readonly ISystemClock _clock;

    public IdempotencyStore(IRepository<IdempotencyRecord> records, ISystemClock clock)
    {
        _records = records;
        _clock = clock;
    }

    public async Task<IdempotencyEntry?> GetAsync(string scope, string key, CancellationToken ct = default)
    {
        var record = await _records.FirstOrDefaultAsync(
            r => r.Scope == scope && r.IdempotencyKey == key && r.ExpireAt > _clock.UtcNow, ct);
        return record is null
            ? null
            : new IdempotencyEntry(record.IdempotencyKey, record.Scope, record.RequestHash,
                record.Response, record.Status, record.ExpireAt);
    }

    public async Task<bool> ReserveAsync(string scope, string key, string requestHash, TimeSpan ttl,
        CancellationToken ct = default)
    {
        var existing = await _records.FirstOrDefaultAsync(
            r => r.Scope == scope && r.IdempotencyKey == key, ct);

        if (existing is not null)
        {
            if (existing.ExpireAt <= _clock.UtcNow)
            {
                await _records.SoftDeleteAsync(existing, ct);
            }
            else
            {
                // Concurrent duplicate: only the same payload is allowed to proceed to replay.
                return existing.RequestHash == requestHash;
            }
        }

        var record = new IdempotencyRecord
        {
            IdempotencyKey = key,
            Scope = scope,
            RequestHash = requestHash,
            Status = "InProgress",
            ExpireAt = _clock.UtcNow.Add(ttl)
        };
        await _records.InsertAsync(record, ct);
        return true;
    }

    public async Task CompleteAsync(string scope, string key, string response, CancellationToken ct = default)
    {
        var record = await _records.FirstOrDefaultAsync(
            r => r.Scope == scope && r.IdempotencyKey == key, ct);
        if (record is null)
        {
            return;
        }

        record.Response = response;
        record.Status = "Completed";
        await _records.UpdateAsync(record, ct);
    }

    public async Task ReleaseAsync(string scope, string key, CancellationToken ct = default)
    {
        var record = await _records.FirstOrDefaultAsync(
            r => r.Scope == scope && r.IdempotencyKey == key, ct);
        if (record is not null)
        {
            await _records.SoftDeleteAsync(record, ct);
        }
    }
}
