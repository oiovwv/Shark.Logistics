using SqlSugar;
using Shark.SharedKernel.Abstractions;

namespace Shark.Platform.Infrastructure.Persistence;

/// <summary>
/// A08: fully asynchronous request-level transaction. Replaces the legacy TranAOP Task.WaitAll,
/// which blocked threads and shared a singleton SqlSugarScope (transaction cross-talk / deadlocks).
/// Uses the IAdo transaction API available on ISqlSugarClient.
/// </summary>
public sealed class SqlSugarUnitOfWork : IUnitOfWork
{
    private readonly ISqlSugarClient _db;

    public SqlSugarUnitOfWork(ISqlSugarClient db) => _db = db;

    public async Task<T> ExecuteAsync<T>(Func<Task<T>> action, CancellationToken ct = default)
    {
        await _db.Ado.BeginTranAsync();
        try
        {
            var result = await action();
            await _db.Ado.CommitTranAsync();
            return result;
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }
    }

    public async Task ExecuteAsync(Func<Task> action, CancellationToken ct = default)
    {
        await _db.Ado.BeginTranAsync();
        try
        {
            await action();
            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }
    }
}
