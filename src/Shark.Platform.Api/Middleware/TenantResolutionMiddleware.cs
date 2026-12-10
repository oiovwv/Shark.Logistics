using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shark.Platform.Application.Abstractions;
using Shark.Platform.Application.Contracts;
using Shark.SharedKernel.Errors;
using Shark.SharedKernel.Tenancy;

namespace Shark.Platform.Api.Middleware;

/// <summary>
/// Docs 1.3.2. Resolution order: authenticated JWT tenant_code -> bound API Key -> login entry ->
/// optional subdomain. X-Tenant-Code is server-to-server only and must match the API Key binding.
/// A platform administrator token is never allowed on tenant business endpoints.
/// </summary>
public sealed class TenantResolutionMiddleware
{
    private static readonly string[] InfrastructurePaths =
    {
        "/health", "/swagger", "/favicon.ico", "/_framework"
    };

    private static readonly string[] PlatformPaths =
    {
        ApiRoutes.TenantProvision, ApiRoutes.PlatformLogin
    };

    private static readonly string[] AuthenticationPaths = { ApiRoutes.Login, ApiRoutes.Refresh };

    private readonly RequestDelegate _next;

    public TenantResolutionMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, ITenantContext tenantContext,
        ITenantConnectionHolder holder, ITenantDbProvider provider, IConfiguration configuration,
        ILogger<TenantResolutionMiddleware> logger)
    {
        var path = context.Request.Path.Value ?? string.Empty;

        if (InfrastructurePaths.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
        {
            await _next(context);
            return;
        }

        if (PlatformPaths.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
        {
            InitializePlatform(context, tenantContext);
            await _next(context);
            return;
        }

        string? tenantCode = null;

        // 1) Authenticated user: tenant_code is a signed claim.
        if (context.User.Identity?.IsAuthenticated == true)
        {
            tenantCode = context.User.FindFirst(ClaimNames.TenantCode)?.Value;
            if (string.Equals(tenantCode, "PLATFORM", StringComparison.Ordinal))
            {
                throw AppException.Forbidden("Platform admin token cannot be used on tenant business endpoints.");
            }
        }

        // 2) Server-to-server API Key. The header tenant must equal the configured binding.
        if (string.IsNullOrEmpty(tenantCode))
        {
            var apiKey = context.Request.Headers[ContractHeaders.ApiKey].ToString();
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                var bound = configuration[$"ServiceClients:{apiKey}"];
                if (string.IsNullOrEmpty(bound))
                {
                    throw AppException.Forbidden("Unknown API Key.");
                }

                var headerTenant = context.Request.Headers[ContractHeaders.TenantCode].ToString();
                if (!string.IsNullOrWhiteSpace(headerTenant) &&
                    !string.Equals(headerTenant, bound, StringComparison.Ordinal))
                {
                    throw AppException.Forbidden("X-Tenant-Code does not match the API Key binding.");
                }

                tenantCode = bound;
            }
        }

        // 3) Authentication entry point: before a JWT exists, tenantCode is required in the login payload.
        if (string.IsNullOrEmpty(tenantCode) &&
            AuthenticationPaths.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
        {
            tenantCode = await ReadAuthenticationTenantCodeAsync(context);
        }

        // 4) Optional subdomain {tenant}.api.example.com.
        tenantCode ??= ResolveSubdomain(context.Request.Host.Host);

        if (string.IsNullOrWhiteSpace(tenantCode))
        {
            throw new AppException(ErrorCodes.TenantNotResolved,
                "tenant_code could not be resolved from credentials.", 400);
        }

        var connection = await provider.ResolveAsync(tenantCode, context.RequestAborted);
        if (connection is null)
        {
            throw AppException.Forbidden($"Tenant '{tenantCode}' is unknown, inactive or has no active database.");
        }

        holder.Bind(connection);
        tenantContext.Initialize(BuildDescriptor(context, tenantCode, connection));
        logger.LogDebug("Resolved tenant {TenantCode} -> database {DatabaseName}",
            tenantCode, connection.DatabaseName);

        await _next(context);
    }

    private static TenantDescriptor BuildDescriptor(HttpContext context, string tenantCode,
        TenantConnection connection)
    {
        var user = context.User;
        var userId = user.Identity?.IsAuthenticated == true
            ? user.FindFirst("sub")?.Value ?? user.FindFirst("nameid")?.Value
            : null;
        var isPlatformAdmin = user.Identity?.IsAuthenticated == true &&
            string.Equals(user.FindFirst(ClaimNames.PlatformAdmin)?.Value, "true", StringComparison.OrdinalIgnoreCase);

        return new TenantDescriptor(
            tenantCode,
            connection.TenantDatabaseId,
            userId,
            (context.Items["traceId"] as string) ?? string.Empty,
            isPlatformAdmin,
            ParseIds(user.FindFirst(ClaimNames.OwnerScope)?.Value),
            ParseIds(user.FindFirst(ClaimNames.WarehouseScope)?.Value));
    }

    private static void InitializePlatform(HttpContext context, ITenantContext tenantContext)
    {
        if (context.User.Identity?.IsAuthenticated != true || tenantContext.IsResolved)
        {
            return;
        }

        tenantContext.Initialize(new TenantDescriptor(
            "PLATFORM", 0, context.User.FindFirst("sub")?.Value,
            (context.Items["traceId"] as string) ?? string.Empty, true,
            Array.Empty<long>(), Array.Empty<long>()));
    }

    private static IReadOnlyCollection<long> ParseIds(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
        {
            return Array.Empty<long>();
        }

        return csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => long.TryParse(part, out var id) ? id : 0)
            .Where(id => id > 0)
            .Distinct()
            .ToArray();
    }

    private static string? ResolveSubdomain(string host)
    {
        var parts = host.Split('.');
        if (parts.Length < 3)
        {
            return null;
        }

        var first = parts[0];
        return first is "www" or "api" or "localhost" ? null : first;
    }

    private static async Task<string?> ReadAuthenticationTenantCodeAsync(HttpContext context)
    {
        context.Request.EnableBuffering();
        using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, leaveOpen: true);
        var body = await reader.ReadToEndAsync(context.RequestAborted);
        context.Request.Body.Position = 0;
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            foreach (var name in new[] { "tenantCode", "TenantCode", "tenant_code" })
            {
                if (document.RootElement.TryGetProperty(name, out var value) &&
                    value.ValueKind == JsonValueKind.String)
                {
                    return value.GetString();
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }
}
