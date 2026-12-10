using System.Text.Json;
using Microsoft.Extensions.Logging;
using Shark.SharedKernel.Errors;
using Shark.SharedKernel.Results;
using Shark.SharedKernel.Tenancy;

namespace Shark.Platform.Api.Middleware;

/// <summary>A05: one error envelope for every endpoint; stack traces never leave the server.</summary>
public sealed class GlobalExceptionMiddleware
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, ITenantContext tenantContext)
    {
        try
        {
            await _next(context);
        }
        catch (AppException ex)
        {
            _logger.LogWarning(ex, "Business error {Code} on {Path}", ex.Code, context.Request.Path);
            await WriteAsync(context, ex.HttpStatus,
                ApiResult.Fail(ex.Code, ex.Message, tenantContext.TraceId, ex.Details));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception on {Path}", context.Request.Path);
            await WriteAsync(context, 500,
                ApiResult.Fail(ErrorCodes.Internal, "Internal server error.", tenantContext.TraceId));
        }
    }

    private static async Task WriteAsync(HttpContext context, int status, ApiResponse response)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json; charset=utf-8";
        await JsonSerializer.SerializeAsync(context.Response.Body, response, Json);
    }
}
