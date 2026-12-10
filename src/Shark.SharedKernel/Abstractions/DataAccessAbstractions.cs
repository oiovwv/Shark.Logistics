using System.Linq.Expressions;
using Shark.SharedKernel.Primitives;
using Shark.SharedKernel.Results;

namespace Shark.SharedKernel.Abstractions;

/// <summary>
/// Persistence port shared by every module. Implementations live in each module's Infrastructure
/// (assemblies never reference another module's Infrastructure, docs 2.2); the Host wires the
/// implementation through DI so Application layers stay ORM-agnostic.
/// </summary>
public interface IRepository<T> where T : EntityBase, new()
{
    Task<T?> GetByIdAsync(long id, CancellationToken ct = default);

    Task<T?> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default);

    Task<List<T>> ListAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default);

    Task<PagedResult<T>> PagedAsync(Expression<Func<T, bool>> predicate, int page, int pageSize, CancellationToken ct = default);

    Task<bool> AnyAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default);

    /// <summary>Insert with audit fields filled in. For append-only tables this is the only allowed write.</summary>
    Task<long> InsertAsync(T entity, CancellationToken ct = default);

    Task InsertRangeAsync(IReadOnlyCollection<T> entities, CancellationToken ct = default);

    /// <summary>Update guarded by version (optimistic lock). Returns false on version conflict.</summary>
    Task<bool> UpdateAsync(T entity, CancellationToken ct = default);

    Task SoftDeleteAsync(T entity, CancellationToken ct = default);

    Task<decimal> SumAsync(Expression<Func<T, bool>> predicate, Expression<Func<T, decimal>> selector, CancellationToken ct = default);
}

/// <summary>Request-level async transaction (docs 1.3.3 / A08). No Task.WaitAll, no global SqlSugarScope.</summary>
public interface IUnitOfWork
{
    Task<T> ExecuteAsync<T>(Func<Task<T>> action, CancellationToken ct = default);

    Task ExecuteAsync(Func<Task> action, CancellationToken ct = default);
}
