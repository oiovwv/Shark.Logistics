using Microsoft.Extensions.Logging;
using Shark.Platform.Application.Contracts;
using Shark.SharedKernel.Tenancy;

namespace Shark.Platform.Api.Middleware;

/// <summary>A09: X-Request-Id is propagated, echoed, and attached to every log scope.</summary>
public sealed class TraceIdMiddleware
{
    private readonly RequestDelegate _next;

    public TraceIdMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, ITenantContext tenantContext,
        ILogger<TraceIdMiddleware> logger)
    {
        var header = context.Request.Headers[ContractHeaders.RequestId].ToString();
        var traceId = string.IsNullOrWhiteSpace(header) ? Guid.NewGuid().ToString("N") : header.Trim();
        if (traceId.Length > 64)
        {
            traceId = traceId[..64];
        }

        tenantContext.SetTraceId(traceId);
        context.Items["traceId"] = traceId;
        context.Response.Headers[ContractHeaders.RequestId] = traceId;
        context.Response.Headers[ContractHeaders.ContractVersion] = ContractHeaders.ContractVersionValue;

        using var scope = logger.BeginScope(new Dictionary<string, object> { ["TraceId"] = traceId });
        await _next(context);
    }
}
