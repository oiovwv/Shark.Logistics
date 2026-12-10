using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shark.SharedKernel.Errors;
using Shark.SharedKernel.Results;
using Shark.SharedKernel.Tenancy;
using Shark.Wms.Application.Contracts;
using Shark.Wms.Application.Services;

namespace Shark.Wms.Api.Controllers;

/// <summary>D05 inventory API. Reservations are marked optional in docs 4.2 and deferred.</summary>
[ApiController]
[Authorize]
[Route("api/v1/wms/inventory")]
public sealed class InventoryController : ControllerBase
{
    private readonly IStockQueryService _service;
    private readonly ITenantContext _tenantContext;

    public InventoryController(IStockQueryService service, ITenantContext tenantContext)
    {
        _service = service;
        _tenantContext = tenantContext;
    }

    [HttpPost("query")]
    public async Task<ApiResponse<PagedDto<InventorySnapshotDto>>> Query(
        [FromBody] InventoryQueryRequest request, CancellationToken ct) =>
        ApiResult.Ok(await _service.QueryAsync(request, ct), _tenantContext.TraceId);

    [HttpGet("snapshots")]
    public async Task<ApiResponse<PagedDto<InventorySnapshotDto>>> Snapshots(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        ApiResult.Ok(await _service.SnapshotsAsync(page, pageSize, ct), _tenantContext.TraceId);

    [HttpPost("reservations")]
    public Task<ApiResponse<object>> Reserve() =>
        throw new AppException("WMS-501-NOT_IMPLEMENTED",
            "Inventory reservations are optional in v1 and not implemented in phase 1.", 501);
}
