using Shark.Platform.Application.Abstractions;
using Shark.Platform.Application.Dtos;
using Shark.SharedKernel.Errors;
using Shark.SharedKernel.Guards;
using Shark.SharedKernel.Tenancy;

namespace Shark.Platform.Application.Services;

public interface ITenantProvisioningService
{
    Task<TenantProvisionResponse> ProvisionAsync(TenantRegistrationRequest request, CancellationToken ct = default);
}

/// <summary>
/// A02: registers a 3PL in the control database. The business database is created and migrated
/// by Shark.MigrationRunner; this service never creates tables at runtime (docs 1.2).
/// Cross-tenant operations are always audited through the control database, not the tenant audit log.
/// </summary>
public sealed class TenantProvisioningService : ITenantProvisioningService
{
    private readonly IControlDatabase _control;
    private readonly IConnectionStringProtector _protector;
    private readonly ITenantContext _tenantContext;

    public TenantProvisioningService(IControlDatabase control, IConnectionStringProtector protector,
        ITenantContext tenantContext)
    {
        _control = control;
        _protector = protector;
        _tenantContext = tenantContext;
    }

    public async Task<TenantProvisionResponse> ProvisionAsync(TenantRegistrationRequest request,
        CancellationToken ct = default)
    {
        var code = Guard.NotEmpty(request.TenantCode, nameof(request.TenantCode));
        Guard.Ensure(System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Za-z0-9_-]{2,32}$"),
            "TenantCode must be 2-32 letters, digits, underscore or hyphen.");
        Guard.NotEmpty(request.TenantName, nameof(request.TenantName));
        Guard.NotEmpty(request.ConnectionString, nameof(request.ConnectionString));
        Guard.NotEmpty(request.DatabaseName, nameof(request.DatabaseName));

        if (await _control.TenantCodeExistsAsync(code, ct))
        {
            throw AppException.Conflict(ErrorCodes.PlatformConflict, $"Tenant '{code}' already exists.");
        }

        // Connection strings are encrypted at rest. The plain value exists only in this call stack.
        var encrypted = _protector.Protect(request.ConnectionString);
        var databaseId = await _control.InsertTenantAsync(request, encrypted, request.DatabaseName, ct);
        await _control.InsertProvisionLogAsync(databaseId, "Provision", _tenantContext.UserId ?? "platform",
            $"Registered 3PL '{code}' -> database '{request.DatabaseName}'.", _tenantContext.TraceId, ct);

        return new TenantProvisionResponse(code, databaseId, request.DatabaseName, "Active", true);
    }
}
