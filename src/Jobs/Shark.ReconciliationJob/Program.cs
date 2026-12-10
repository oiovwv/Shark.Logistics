using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shark.Platform.Application;
using Shark.Platform.Application.Abstractions;
using Shark.Platform.Infrastructure;
using Shark.Wms.Infrastructure;
using Shark.Wms.Infrastructure.ReadModel;

// Daily reconciliation (docs 4.7): ledger vs snapshot. Differences are reported and alerted on,
// NEVER auto-corrected.
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddPlatformApplication();
builder.Services.AddPlatformInfrastructure(builder.Configuration);
builder.Services.AddWmsInfrastructure();

var host = builder.Build();
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ReconciliationJob");
var days = int.TryParse(GetArgument(args, "--days"), out var parsed) ? Math.Max(1, parsed) : 1;
var from = DateTime.UtcNow.Date.AddDays(-days);
var to = DateTime.UtcNow;
var hasDifferences = false;

using (var controlScope = host.Services.CreateScope())
{
    var control = controlScope.ServiceProvider.GetRequiredService<IControlDatabase>();
    var tenants = await control.ListActiveConnectionsAsync();

    foreach (var tenant in tenants)
    {
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantConnectionHolder>().Bind(tenant);
        var readModel = scope.ServiceProvider.GetRequiredService<WmsStockReadModel>();
        var report = await readModel.ReconcileAsync(from, to);

        logger.LogInformation(
            "[{Tenant}] ledger rows {Ledger}, snapshots {Snapshots}, differences {Differences}",
            tenant.TenantCode, report.LedgerRows, report.SnapshotRows, report.Differences.Count);

        foreach (var difference in report.Differences)
        {
            hasDifferences = true;
            logger.LogError(
                "[{Tenant}] stock mismatch dimension {Dimension}: ledger {Ledger}, snapshot {Snapshot}, delta {Delta}",
                tenant.TenantCode, difference.Dimension, difference.LedgerOnHand,
                difference.SnapshotOnHand, difference.Delta);
        }
    }
}

return hasDifferences ? 1 : 0;

static string? GetArgument(string[] args, string name)
{
    for (var i = 0; i < args.Length - 1; i++)
    {
        if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
        {
            return args[i + 1];
        }
    }

    return null;
}
