using AutoMapper;
using Microsoft.Extensions.DependencyInjection;
using Shark.Platform.Application.Abstractions;
using Shark.Platform.Application.Mapping;
using Shark.Platform.Application.Services;
using Shark.SharedKernel.Abstractions;
using Shark.SharedKernel.Clock;
using Shark.SharedKernel.Ids;

namespace Shark.Platform.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddPlatformApplication(this IServiceCollection services)
    {
        services.AddSingleton<ISystemClock, SystemClock>();
        services.AddSingleton<IIdGenerator>(_ => SnowflakeIdGenerator.Default);

        services.AddScoped<ITenantProvisioningService, TenantProvisioningService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<IIdempotencyService, IdempotencyService>();
        services.AddScoped<IOutboxWriter, OutboxService>();
        services.AddScoped<MasterDataService>();

        var configuration = new MapperConfiguration(cfg => cfg.AddProfile<MasterDataProfile>());
        services.AddSingleton(configuration.CreateMapper());

        return services;
    }
}
