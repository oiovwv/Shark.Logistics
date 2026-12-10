using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using Shark.Platform.Application.Abstractions;
using Shark.Platform.Infrastructure.Audit;
using Shark.Platform.Infrastructure.Caching;
using Shark.Platform.Infrastructure.Migration;
using Shark.Platform.Infrastructure.Persistence;
using Shark.Platform.Infrastructure.Security;
using Shark.Platform.Infrastructure.Tenancy;
using Shark.SharedKernel.Abstractions;
using Shark.SharedKernel.Idempotency;
using Shark.SharedKernel.Tenancy;

namespace Shark.Platform.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPlatformInfrastructure(this IServiceCollection services,
        IConfiguration configuration)
    {
        var controlConnectionString = configuration.GetConnectionString("Control")
            ?? configuration["ControlDatabase:ConnectionString"]
            ?? throw new InvalidOperationException("Control database connection string is not configured.");
        var controlDbType = configuration["ControlDatabase:DbType"] ?? "SqlServer";

        services.AddDataProtection().SetApplicationName("Shark.Platform");
        services.AddMemoryCache();
        services.Configure<JwtOptions>(configuration.GetSection("Jwt"));

        // Every request gets its own resolution context and its own tenant connection.
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddScoped<ITenantConnectionHolder, TenantConnectionHolder>();

        // Scoped ISqlSugarClient (docs 1.3.3). The connection is bound by the tenant middleware
        // before any handler resolves the client. Control DB is a separate client instance.
        services.AddScoped<ISqlSugarClient>(sp =>
        {
            var holder = sp.GetRequiredService<ITenantConnectionHolder>();
            var connection = holder.Current
                ?? throw new InvalidOperationException(
                    "Tenant connection has not been resolved. Ensure TenantResolutionMiddleware runs first.");
            return SqlSugarClientFactory.Create(connection);
        });
        services.AddScoped(_ => new ControlDb(controlConnectionString, controlDbType));

        services.AddScoped<IControlDatabase, ControlDatabase>();
        services.AddScoped<ITenantDbProvider, TenantDbProvider>();
        services.AddScoped<IMasterDataLookup, MasterDataLookup>();
        services.AddScoped<IConnectionStringProtector, ConnectionStringProtector>();
        services.AddScoped<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();

        services.AddScoped(typeof(IRepository<>), typeof(SqlSugarRepository<>));
        services.AddScoped<IUnitOfWork, SqlSugarUnitOfWork>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddScoped<INumberSequence, NumberSequenceStore>();
        services.AddScoped<IDictionaryCache, DictionaryCache>();
        services.AddScoped<IAuditLogger, TenantAuditLogger>();
        services.AddScoped<IMigrationRunner, SqlScriptMigrationRunner>();

        return services;
    }
}
