using Microsoft.Extensions.DependencyInjection;
using Shark.Wms.Application.Services;
using Shark.Wms.Domain.Abstractions;

namespace Shark.Wms.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddWmsApplication(this IServiceCollection services)
    {
        services.AddScoped<IStockLedger, StockLedgerService>();
        services.AddScoped<IInboundService, InboundService>();
        services.AddScoped<IOutboundService, OutboundService>();
        services.AddScoped<IStockQueryService, StockQueryService>();
        return services;
    }
}
