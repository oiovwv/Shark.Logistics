using System.Text.Json;
using Shark.SharedKernel.Errors;
using Shark.SharedKernel.Guards;
using Shark.SharedKernel.Idempotency;
using Shark.SharedKernel.Ids;
using Shark.SharedKernel.Primitives;
using Shark.SharedKernel.Results;
using Xunit;

namespace Shark.UnitTests.Kernel;

public class PrimitivesTests
{
    private sealed class Sample : EntityBase
    {
        public string Name { get; set; } = string.Empty;
    }

    [Fact]
    public void MarkCreated_FillsAuditColumnsAndGeneratesId()
    {
        var entity = new Sample();
        var now = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        entity.MarkCreated("operator-1", now);

        Assert.NotEqual(0, entity.Id);
        Assert.Equal(now, entity.CreateTime);
        Assert.Equal("operator-1", entity.CreateBy);
        Assert.Equal(0, entity.Version);
        Assert.False(entity.IsDeleted);

        var firstId = entity.Id;
        entity.MarkCreated("operator-2", now);
        Assert.Equal(firstId, entity.Id); // ids are never regenerated
    }

    [Fact]
    public void CommonColumns_AreAllPresentOnEntityBase()
    {
        var names = typeof(EntityBase).GetProperties().Select(p => p.Name).ToHashSet();
        foreach (var column in new[] { "Id", "CreateTime", "CreateBy", "ModifyTime", "ModifyBy", "Version", "IsDeleted" })
        {
            Assert.Contains(column, names);
        }
    }

    [Fact]
    public void Snowflake_IsUniqueMonotonicAndRejectsClockRollback()
    {
        var now = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        var generator = new SnowflakeIdGenerator(3, 2, () => now);

        // Stay below the 12-bit per-millisecond sequence limit: the frozen clock cannot advance.
        var ids = Enumerable.Range(0, 1000).Select(_ => generator.NewId()).ToArray();
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.True(ids.SequenceEqual(ids.OrderBy(x => x)));

        now = now.AddMilliseconds(-1);
        Assert.Throws<InvalidOperationException>(() => generator.NewId());
    }

    [Fact]
    public void Snowflake_WorkerAndDataCenterAreBounded()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SnowflakeIdGenerator(32, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SnowflakeIdGenerator(0, 32));
    }

    [Fact]
    public void Guard_ProducesBadRequestWithStableCode()
    {
        Assert.Equal("WH1", Guard.NotEmpty(" WH1 ", "warehouseCode")); // NotEmpty trims
        Assert.Throws<AppException>(() => Guard.NotEmpty("  ", "warehouseCode"));
        Assert.Throws<AppException>(() => Guard.Positive(0m, "qty"));
        Assert.Throws<AppException>(() => Guard.NonNegative(-1m, "qty"));
        Assert.Throws<AppException>(() => Guard.Ensure(false, "broken"));
    }

    [Fact]
    public void ApiResponse_EnvelopeSerializesWithCamelCaseAndNoExtraFields()
    {
        var response = ApiResult.Ok(new { orderNo = "OB001" }, "trace-1");
        var json = JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var document = JsonDocument.Parse(json);

        var names = document.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToArray();
        Assert.Equal(new[] { "code", "data", "message", "traceId" }, names);
        Assert.Equal("0", document.RootElement.GetProperty("code").GetString());
        Assert.Equal("trace-1", document.RootElement.GetProperty("traceId").GetString());
    }

    [Fact]
    public void ApiResult_FailKeepsCodeAndTraceId()
    {
        var response = ApiResult.Fail(ErrorCodes.Internal, "Internal server error.", "trace-2");
        Assert.Equal(ErrorCodes.Internal, response.Code);
        Assert.Equal("trace-2", response.TraceId);
        Assert.Null(response.Data);
    }

    [Fact]
    public void IdempotencyHash_IsStableAndPayloadSensitive()
    {
        var a = IdempotencyHash.Compute("{\"qty\":1}");
        var b = IdempotencyHash.Compute("{\"qty\":1}");
        var c = IdempotencyHash.Compute("{\"qty\":2}");

        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.Equal(64, a.Length);
    }

    [Fact]
    public void AppException_FactoriesCarryTheDocumentedHttpStatuses()
    {
        Assert.Equal(400, AppException.BadRequest("x").HttpStatus);
        Assert.Equal(401, AppException.Unauthorized().HttpStatus);
        Assert.Equal(403, AppException.Forbidden().HttpStatus);
        Assert.Equal(404, AppException.NotFound().HttpStatus);
        Assert.Equal(409, AppException.InvalidState("x").HttpStatus);
        Assert.Equal(422, AppException.InsufficientStock("x").HttpStatus);
    }
}
