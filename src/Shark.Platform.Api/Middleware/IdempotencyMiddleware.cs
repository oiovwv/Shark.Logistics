using Shark.Platform.Application.Contracts;
using Shark.SharedKernel.Errors;

namespace Shark.Platform.Api.Middleware;

/// <summary>
/// Docs 4.1/4.7: Idempotency-Key is mandatory for write endpoints. The actual replay/record logic
/// lives in IIdempotencyService so it can share the same transaction as the business write.
/// </summary>
public sealed class IdempotencyMiddleware
{
    public const string ItemKey = "IdempotencyKey";
    private static readonly string[] ExemptPaths = { ApiRoutes.Login, ApiRoutes.Refresh };

    private readonly RequestDelegate _next;

    public IdempotencyMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        var isWrite = HttpMethods.IsPost(context.Request.Method) ||
                      HttpMethods.IsPut(context.Request.Method) ||
                      HttpMethods.IsPatch(context.Request.Method) ||
                      HttpMethods.IsDelete(context.Request.Method);

        if (isWrite && path.StartsWith(ApiRoutes.Base, StringComparison.OrdinalIgnoreCase) &&
            !ExemptPaths.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
        {
            var key = context.Request.Headers[ContractHeaders.IdempotencyKey].ToString();
            if (string.IsNullOrWhiteSpace(key))
            {
                throw AppException.BadRequest("Idempotency-Key header is required for write endpoints.");
            }

            if (key.Length > 128)
            {
                throw AppException.BadRequest("Idempotency-Key must be at most 128 characters.");
            }

            context.Items[ItemKey] = key.Trim();
        }

        await _next(context);
    }
}
