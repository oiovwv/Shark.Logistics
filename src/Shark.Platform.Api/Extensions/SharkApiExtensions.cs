using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Shark.Platform.Api.Filters;
using Shark.Platform.Api.Middleware;

namespace Shark.Platform.Api.Extensions;

public static class SharkApiExtensions
{
    /// <summary>Registers controllers from the platform assembly; the Host chains other module parts.</summary>
    public static IMvcBuilder AddSharkControllers(this IServiceCollection services) =>
        services.AddControllers(options => options.Filters.Add<ValidationActionFilter>())
            .AddApplicationPart(typeof(Controllers.TenantsController).Assembly);

    /// <summary>
    /// Middleware order is part of the contract: the exception handler must be outermost,
    /// traceId must exist before tenant resolution, and tenant resolution must precede any Db access.
    /// </summary>
    public static IApplicationBuilder UseSharkPipeline(this IApplicationBuilder app)
    {
        app.UseMiddleware<GlobalExceptionMiddleware>();
        app.UseMiddleware<TraceIdMiddleware>();
        app.UseMiddleware<RejectTenantInBodyMiddleware>();
        app.UseAuthentication();
        app.UseMiddleware<TenantResolutionMiddleware>();
        app.UseRateLimiter();
        app.UseMiddleware<IdempotencyMiddleware>();
        app.UseAuthorization();
        return app;
    }
}
