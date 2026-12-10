using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shark.Platform.Application.Dtos;
using Shark.Platform.Application.Services;
using Shark.SharedKernel.Results;
using Shark.SharedKernel.Tenancy;

namespace Shark.Platform.Api.Controllers;

/// <summary>B01~B05: master data API with paging, validation, permission and owner-scope isolation.</summary>
[ApiController]
[Authorize]
[Route("api/v1/master")]
public sealed class MasterDataController : ControllerBase
{
    private readonly MasterDataService _service;
    private readonly ITenantContext _tenantContext;

    public MasterDataController(MasterDataService service, ITenantContext tenantContext)
    {
        _service = service;
        _tenantContext = tenantContext;
    }

    private string TraceId => _tenantContext.TraceId;

    [HttpPost("warehouses")]
    public async Task<ApiResponse<WarehouseDto>> CreateWarehouse(
        [FromBody] CreateWarehouseRequest request, CancellationToken ct) =>
        ApiResult.Ok(await _service.CreateWarehouseAsync(request, ct), TraceId);

    [HttpGet("warehouses")]
    public async Task<ApiResponse<PagedResult<WarehouseDto>>> QueryWarehouses(
        [FromQuery] PagedQuery query, CancellationToken ct) =>
        ApiResult.Ok(await _service.QueryWarehousesAsync(query, ct), TraceId);

    [HttpPost("owners")]
    public async Task<ApiResponse<OwnerDto>> CreateOwner(
        [FromBody] CreateOwnerRequest request, CancellationToken ct) =>
        ApiResult.Ok(await _service.CreateOwnerAsync(request, ct), TraceId);

    [HttpGet("owners")]
    public async Task<ApiResponse<PagedResult<OwnerDto>>> QueryOwners(
        [FromQuery] PagedQuery query, CancellationToken ct) =>
        ApiResult.Ok(await _service.QueryOwnersAsync(query, ct), TraceId);

    [HttpPost("projects")]
    public async Task<ApiResponse<ProjectDto>> CreateProject(
        [FromBody] CreateProjectRequest request, CancellationToken ct) =>
        ApiResult.Ok(await _service.CreateProjectAsync(request, ct), TraceId);

    [HttpGet("projects")]
    public async Task<ApiResponse<PagedResult<ProjectDto>>> QueryProjects(
        [FromQuery] PagedQuery query, CancellationToken ct) =>
        ApiResult.Ok(await _service.QueryProjectsAsync(query, ct), TraceId);

    [HttpPost("skus")]
    public async Task<ApiResponse<SkuDto>> CreateSku(
        [FromBody] CreateSkuRequest request, CancellationToken ct) =>
        ApiResult.Ok(await _service.CreateSkuAsync(request, ct), TraceId);

    [HttpGet("skus")]
    public async Task<ApiResponse<PagedResult<SkuDto>>> QuerySkus(
        [FromQuery] PagedQuery query, CancellationToken ct) =>
        ApiResult.Ok(await _service.QuerySkusAsync(query, ct), TraceId);
}
