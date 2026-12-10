using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Shark.Host.HealthChecks;
using Shark.Platform.Api.Extensions;
using Shark.Platform.Application;
using Shark.Platform.Application.Contracts;
using Shark.Platform.Infrastructure;
using Shark.Wms.Api.Controllers;
using Shark.Wms.Application;
using Shark.Wms.Infrastructure;

namespace Shark.Host.Extensions;

/// <summary>
/// Composition root of the modular monolith (ADR-002). The Host wires modules together but
/// contains no business logic. Module assemblies are combined here via MVC application parts.
/// </summary>
public static class HostComposition
{
    public static IServiceCollection AddSharkHost(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPlatformApplication();
        services.AddPlatformInfrastructure(configuration);
        services.AddWmsApplication();
        services.AddWmsInfrastructure();

        services.AddSharkControllers()
            .AddApplicationPart(typeof(OutboundOrdersController).Assembly);

        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "Shark 3PL WMS API",
                Version = "v1",
                Description = "Contract v1.0 - docs/3pl-wms-landing-design-v1.md"
            });
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "User JWT (tenant_code claim) or platform admin JWT."
            });
            options.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
                    },
                    Array.Empty<string>()
                }
            });
        });

        var secret = configuration["Jwt:Secret"];
        if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32)
        {
            throw new InvalidOperationException(
                "Jwt:Secret is missing or too short. Configure it through a secret store / environment variable.");
        }

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.RequireHttpsMetadata = false; // TLS terminates at the ingress in private deployments
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = configuration["Jwt:Issuer"],
                    ValidAudience = configuration["Jwt:Audience"],
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
                    ClockSkew = TimeSpan.FromSeconds(30)
                };
            });
        services.AddAuthorization();

        // A09: rate limit per tenant + endpoint group, 429 with Retry-After semantics.
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("per-tenant", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: context.User.FindFirst(ClaimNames.TenantCode)?.Value
                                 ?? context.Connection.RemoteIpAddress?.ToString()
                                 ?? "anonymous",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 120,
                        Window = TimeSpan.FromMinutes(1),
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        QueueLimit = 0
                    }));
        });

        services.AddHealthChecks()
            .AddCheck<ControlDbHealthCheck>("control-db", tags: new[] { "ready" })
            .AddCheck<TenantDbHealthCheck>("tenant-db", tags: new[] { "ready" });

        if (configuration.GetValue<bool>("Redis:Enabled"))
        {
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = configuration["Redis:ConnectionString"];
                options.InstanceName = "shark:";
            });
        }

        return services;
    }
}
