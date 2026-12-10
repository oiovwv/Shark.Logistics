using Microsoft.Extensions.DependencyInjection;
using Shark.Wms.Infrastructure.ReadModel;

namespace Shark.Wms.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddWmsInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<WmsStockReadModel>();
        return services;
    }
}
