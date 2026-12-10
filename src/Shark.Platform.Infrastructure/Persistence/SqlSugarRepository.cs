using System.Linq.Expressions;
using SqlSugar;
using Shark.SharedKernel.Abstractions;
using Shark.SharedKernel.Clock;
using Shark.SharedKernel.Primitives;
using Shark.SharedKernel.Results;
using Shark.SharedKernel.Tenancy;

namespace Shark.Platform.Infrastructure.Persistence;

/// <summary>
/// Rewritten tenant/soft-delete repository (docs 1.2 / 2.5 step 4):
/// - Scoped ISqlSugarClient, never a global SqlSugarScope;
/// - soft-delete filter on every read;
/// - audit fields filled automatically;
/// - optimistic lock via version on every update.
/// No runtime CodeFirst: tables come from versioned scripts in db/.
/// </summary>
public sealed class SqlSugarRepository<T> : IRepository<T> where T : EntityBase, new()
{
    private readonly ISqlSugarClient _db;
    private readonly ITenantContext _tenantContext;
    private readonly ISystemClock _clock;

    public SqlSugarRepository(ISqlSugarClient db, ITenantContext tenantContext, ISystemClock clock)
    {
        _db = db;
        _tenantContext = tenantContext;
        _clock = clock;
    }

    private string Actor => _tenantContext.UserId ?? "system";

    public async Task<T?> GetByIdAsync(long id, CancellationToken ct = default)
    {
        var rows = await _db.Queryable<T>()
            .Where(e => e.Id == id && !e.IsDeleted)
            .Take(1).ToListAsync();
        return rows.FirstOrDefault();
    }

    public async Task<T?> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default)
    {
        var rows = await _db.Queryable<T>().Where(predicate).Where(e => !e.IsDeleted).Take(1).ToListAsync();
        return rows.FirstOrDefault();
    }

    public async Task<List<T>> ListAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default) =>
        await _db.Queryable<T>().Where(predicate).Where(e => !e.IsDeleted).ToListAsync();

    public async Task<PagedResult<T>> PagedAsync(Expression<Func<T, bool>> predicate, int page, int pageSize,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await _db.Queryable<T>().Where(predicate).Where(e => !e.IsDeleted).CountAsync();
        var items = await _db.Queryable<T>().Where(predicate).Where(e => !e.IsDeleted)
            .OrderBy(e => e.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();

        return new PagedResult<T> { Page = page, PageSize = pageSize, Total = total, Items = items };
    }

    public async Task<bool> AnyAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default)
    {
        var rows = await _db.Queryable<T>().Where(predicate).Where(e => !e.IsDeleted).Take(1).ToListAsync();
        return rows.Count > 0;
    }

    public async Task<long> InsertAsync(T entity, CancellationToken ct = default)
    {
        entity.MarkCreated(Actor, _clock.UtcNow);
        await _db.Insertable(entity).ExecuteCommandAsync();
        return entity.Id;
    }

    public async Task InsertRangeAsync(IReadOnlyCollection<T> entities, CancellationToken ct = default)
    {
        if (entities.Count == 0)
        {
            return;
        }

        foreach (var entity in entities)
        {
            entity.MarkCreated(Actor, _clock.UtcNow);
        }

        await _db.Insertable(entities.ToList()).ExecuteCommandAsync();
    }

    public async Task<bool> UpdateAsync(T entity, CancellationToken ct = default)
    {
        var expectedVersion = entity.Version;
        entity.MarkModified(Actor, _clock.UtcNow);
        entity.Version = expectedVersion + 1;

        // WHERE version = expected AND is_deleted = 0 -> no lost updates under concurrency.
        return await _db.Updateable(entity)
            .Where(e => e.Version == expectedVersion && !e.IsDeleted)
            .ExecuteCommandHasChangeAsync();
    }

    public async Task SoftDeleteAsync(T entity, CancellationToken ct = default)
    {
        entity.IsDeleted = true;
        await UpdateAsync(entity, ct);
    }

    public async Task<decimal> SumAsync(Expression<Func<T, bool>> predicate,
        Expression<Func<T, decimal>> selector, CancellationToken ct = default)
    {
        // Foundation implementation: correct for bounded reconciliation windows.
        // Replace with a server-side SQL aggregate when a tenant's ledger becomes large.
        var rows = await ListAsync(predicate, ct);
        var project = selector.Compile();
        return rows.Sum(project);
    }
}
