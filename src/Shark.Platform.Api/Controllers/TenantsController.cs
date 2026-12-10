using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shark.Platform.Application.Dtos;
using Shark.Platform.Application.Services;
using Shark.SharedKernel.Results;
using Shark.SharedKernel.Tenancy;

namespace Shark.Platform.Api.Controllers;

/// <summary>
/// A02: separate platform-admin entry point with its own audit trail (plt_tenant_provision_log).
/// NOTE: production must additionally require a PlatformAdmin policy; the Host wires JWT here.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/platform/tenants")]
public sealed class TenantsController : ControllerBase
{
    private readonly ITenantProvisioningService _provisioning;
    private readonly ITenantContext _tenantContext;

    public TenantsController(ITenantProvisioningService provisioning, ITenantContext tenantContext)
    {
        _provisioning = provisioning;
        _tenantContext = tenantContext;
    }

    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<TenantProvisionResponse>), StatusCodes.Status200OK)]
    public async Task<ApiResponse<TenantProvisionResponse>> Provision(
        [FromBody] TenantRegistrationRequest request, CancellationToken ct)
    {
        var result = await _provisioning.ProvisionAsync(request, ct);
        return ApiResult.Ok(result, _tenantContext.TraceId);
    }
}
