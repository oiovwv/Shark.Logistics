using Microsoft.Data.SqlClient;
using Shark.Platform.Application.Abstractions;
using Shark.SharedKernel.Clock;
using Shark.SharedKernel.Ids;

namespace Shark.Platform.Infrastructure.Persistence;

/// <summary>
/// Atomic per-day business number sequence (docs 2.4): OB + yyyyMMdd + 4-digit serial.
/// MERGE ... OUTPUT is a single atomic statement, so concurrent requests cannot reuse a number.
/// SQL Server implementation; other DbType values require their own adapter.
/// </summary>
public sealed class NumberSequenceStore : INumberSequence
{
    private readonly ITenantConnectionHolder _holder;
    private readonly ISystemClock _clock;

    public NumberSequenceStore(ITenantConnectionHolder holder, ISystemClock clock)
    {
        _holder = holder;
        _clock = clock;
    }

    public async Task<string> NextAsync(string prefix, CancellationToken ct = default)
    {
        var connection = _holder.Current ??
            throw new InvalidOperationException("No tenant connection bound to this request.");
        if (!string.Equals(connection.DbType, "SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException($"NumberSequenceStore does not support {connection.DbType} yet.");
        }

        var day = _clock.UtcNow.ToString("yyyyMMdd");
        var key = $"{prefix}_{day}";

        const string sql = @"
MERGE [dbo].[sys_number_sequence] WITH (HOLDLOCK) AS T
USING (SELECT @key AS sequence_key) AS S
    ON T.[sequence_key] = S.sequence_key AND T.[is_deleted] = 0
WHEN MATCHED THEN
    UPDATE SET [current_value] = T.[current_value] + 1
WHEN NOT MATCHED THEN
    INSERT ([id], [sequence_key], [current_value], [prefix], [create_time], [create_by], [version], [is_deleted])
    VALUES (@id, @key, 1, @prefix, SYSUTCDATETIME(), N'system', 0, 0)
OUTPUT inserted.[current_value];";

        await using var db = new SqlConnection(connection.ConnectionString);
        await db.OpenAsync(ct);
        await using var command = new SqlCommand(sql, db);
        command.Parameters.AddWithValue("@key", key);
        command.Parameters.AddWithValue("@id", SnowflakeIdGenerator.Default.NewId());
        command.Parameters.AddWithValue("@prefix", prefix);

        var value = Convert.ToInt64(await command.ExecuteScalarAsync(ct));
        return $"{prefix}{day}{value:D4}";
    }
}
