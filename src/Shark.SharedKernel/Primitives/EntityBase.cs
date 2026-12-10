using Shark.SharedKernel.Ids;

namespace Shark.SharedKernel.Primitives;

/// <summary>
/// Common columns of every business table (docs 2.4):
/// id, create_time, create_by, modify_time, modify_by, version, is_deleted.
/// Deliberately ORM-free: column names are produced by the snake_case mapping in
/// SqlSugarClientFactory. This assembly must never reference an ORM entity.
/// </summary>
public abstract class EntityBase
{
    /// <summary>Snowflake id, bigint primary key.</summary>
    public long Id { get; set; }

    /// <summary>UTC creation time.</summary>
    public DateTime CreateTime { get; set; }

    public string CreateBy { get; set; } = string.Empty;

    public DateTime? ModifyTime { get; set; }

    public string? ModifyBy { get; set; }

    /// <summary>Optimistic-lock version, incremented by the repository on every update.</summary>
    public long Version { get; set; }

    public bool IsDeleted { get; set; }

    public void MarkCreated(string actor, DateTime utcNow)
    {
        if (Id == 0)
        {
            Id = SnowflakeIdGenerator.Default.NewId();
        }

        CreateTime = utcNow;
        CreateBy = actor;
        Version = 0;
        IsDeleted = false;
    }

    public void MarkModified(string actor, DateTime utcNow)
    {
        ModifyTime = utcNow;
        ModifyBy = actor;
    }
}
