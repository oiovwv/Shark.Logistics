using Microsoft.Extensions.Diagnostics.HealthChecks;
using SqlSugar;
using Shark.Platform.Application.Abstractions;

namespace Shark.Host.HealthChecks;

/// <summary>A09: readiness covers both the control database and the resolved tenant database.</summary>
public sealed class ControlDbHealthCheck : IHealthCheck
{
    private readonly IControlDatabase _control;

    public ControlDbHealthCheck(IControlDatabase control) => _control = control;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var tenants = await _control.ListActiveTenantsAsync(cancellationToken);
            return HealthCheckResult.Healthy($"Control database reachable; {tenants.Count} active tenants.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Control database unreachable.", ex);
        }
    }
}

public sealed class TenantDbHealthCheck : IHealthCheck
{
    private readonly ITenantConnectionHolder _holder;
    private readonly ISqlSugarClient _db;

    public TenantDbHealthCheck(ITenantConnectionHolder holder, ISqlSugarClient db)
    {
        _holder = holder;
        _db = db;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (_holder.Current is null)
        {
            return HealthCheckResult.Healthy("No tenant bound on this request; tenant liveness is checked per request.");
        }

        try
        {
            await _db.Ado.ExecuteCommandAsync("SELECT 1");
            return HealthCheckResult.Healthy($"Tenant database '{_holder.Current.DatabaseName}' reachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Tenant database unreachable.", ex);
        }
    }
}
