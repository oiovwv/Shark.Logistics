namespace Shark.SharedKernel.Results;

/// <summary>Standard response envelope (docs 4.1): { code, message, data, traceId }.</summary>
public sealed class ApiResponse<T>
{
    public string Code { get; init; } = "0";
    public string Message { get; init; } = "OK";
    public T? Data { get; init; }
    public string TraceId { get; init; } = string.Empty;
}

public sealed class ApiResponse
{
    public string Code { get; init; } = "0";
    public string Message { get; init; } = "OK";
    public object? Data { get; init; }
    public string TraceId { get; init; } = string.Empty;
}

public static class ApiResult
{
    public static ApiResponse<T> Ok<T>(T data, string traceId) =>
        new() { Code = "0", Message = "OK", Data = data, TraceId = traceId };

    public static ApiResponse Ok(object? data, string traceId) =>
        new() { Code = "0", Message = "OK", Data = data, TraceId = traceId };

    public static ApiResponse Fail(string code, string message, string traceId, object? details = null) =>
        new() { Code = code, Message = message, Data = details, TraceId = traceId };
}

/// <summary>Pagination contract (docs 4.1): page, pageSize, total.</summary>
public sealed class PagedResult<T>
{
    public int Page { get; init; }
    public int PageSize { get; init; }
    public long Total { get; init; }
    public IReadOnlyList<T> Items { get; init; } = Array.Empty<T>();
}
