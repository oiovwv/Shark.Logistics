using System.Text.Json;
using Shark.Platform.Application.Abstractions;
using Shark.Platform.Domain.Tenant;
using Shark.SharedKernel.Abstractions;
using Shark.SharedKernel.Clock;
using Shark.SharedKernel.Tenancy;

namespace Shark.Platform.Infrastructure.Audit;

/// <summary>Tenant-scoped audit log. Platform cross-tenant actions use the control database instead.</summary>
public sealed class TenantAuditLogger : IAuditLogger
{
    private readonly IRepository<SysAuditLog> _logs;
    private readonly ITenantContext _tenantContext;
    private readonly ISystemClock _clock;

    public TenantAuditLogger(IRepository<SysAuditLog> logs, ITenantContext tenantContext, ISystemClock clock)
    {
        _logs = logs;
        _tenantContext = tenantContext;
        _clock = clock;
    }

    public async Task WriteAsync(string action, string resource, object? payload, CancellationToken ct = default)
    {
        var log = new SysAuditLog
        {
            Actor = _tenantContext.UserId ?? "system",
            Action = action,
            Resource = resource,
            TraceId = _tenantContext.TraceId,
            Payload = payload is null ? null : JsonSerializer.Serialize(payload),
            OccurredAt = _clock.UtcNow
        };
        await _logs.InsertAsync(log, ct);
    }
}
