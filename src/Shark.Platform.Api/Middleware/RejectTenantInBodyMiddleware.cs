using System.Text;
using System.Text.Json;
using Shark.Platform.Application.Contracts;
using Shark.SharedKernel.Errors;

namespace Shark.Platform.Api.Middleware;

/// <summary>
/// Docs 1.3.2 hard rule 1: never accept tenantId/tenantCode in a business payload and switch databases.
/// The ONLY exception is the authentication entry point, which needs tenantCode to locate the user
/// because no JWT exists yet (and it still never switches to a caller-chosen database).
/// </summary>
public sealed class RejectTenantInBodyMiddleware
{
    private static readonly HashSet<string> ForbiddenKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "tenantId", "tenantCode", "tenant_id", "tenant_code", "tenant"
    };

    private static readonly string[] ExemptPaths =
    {
        ApiRoutes.Login, ApiRoutes.Refresh, ApiRoutes.PlatformLogin
    };

    private readonly RequestDelegate _next;

    public RejectTenantInBodyMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        var isWrite = HttpMethods.IsPost(context.Request.Method) ||
                      HttpMethods.IsPut(context.Request.Method) ||
                      HttpMethods.IsPatch(context.Request.Method);

        if (!isWrite || ExemptPaths.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase)) ||
            context.Request.ContentLength is > 1_000_000 ||
            context.Request.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) != true)
        {
            await _next(context);
            return;
        }

        context.Request.EnableBuffering();
        using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, leaveOpen: true);
        var body = await reader.ReadToEndAsync(context.RequestAborted);
        context.Request.Body.Position = 0;

        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                using var document = JsonDocument.Parse(body);
                if (document.RootElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (var property in document.RootElement.EnumerateObject())
                    {
                        if (ForbiddenKeys.Contains(property.Name))
                        {
                            throw new AppException(ErrorCodes.TenantInBodyForbidden,
                                "Tenant identity must come from credentials, never from the request body.", 403);
                        }
                    }
                }
            }
            catch (JsonException)
            {
                // Non-JSON payload: the model binder / validation filter will reject it.
            }
        }

        await _next(context);
    }
}
