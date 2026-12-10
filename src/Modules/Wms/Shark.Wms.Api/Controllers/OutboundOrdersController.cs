using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shark.Platform.Application.Abstractions;
using Shark.SharedKernel.Results;
using Shark.SharedKernel.Tenancy;
using Shark.Wms.Application.Contracts;
using Shark.Wms.Application.Services;

namespace Shark.Wms.Api.Controllers;

/// <summary>OMS -> WMS API (docs 4.2). Every write requires Idempotency-Key.</summary>
[ApiController]
[Authorize]
[Route("api/v1/wms/outbound-orders")]
public sealed class OutboundOrdersController : ControllerBase
{
    private readonly IOutboundService _service;
    private readonly IIdempotencyService _idempotency;
    private readonly ITenantContext _tenantContext;

    public OutboundOrdersController(IOutboundService service, IIdempotencyService idempotency,
        ITenantContext tenantContext)
    {
        _service = service;
        _idempotency = idempotency;
        _tenantContext = tenantContext;
    }

    [HttpPost]
    public async Task<ApiResponse<OutboundAcceptedDto>> Create(
        [FromBody] CreateOutboundOrderRequest request,
        [FromHeader(Name = "Idempotency-Key")] string idempotencyKey, CancellationToken ct)
    {
        var result = await _idempotency.ExecuteAsync("wms.outbound.create", idempotencyKey, request,
            () => _service.AcceptAsync(request, idempotencyKey, ct), ct);
        return ApiResult.Ok(result, _tenantContext.TraceId);
    }

    [HttpGet("{externalOrderNo}")]
    public async Task<ApiResponse<OutboundAcceptedDto>> Get(string externalOrderNo, CancellationToken ct) =>
        ApiResult.Ok(await _service.GetAsync(externalOrderNo, ct), _tenantContext.TraceId);

    [HttpPost("{externalOrderNo}/cancel")]
    public async Task<ApiResponse<OutboundAcceptedDto>> Cancel(string externalOrderNo,
        [FromBody] CancelOrderRequest request,
        [FromHeader(Name = "Idempotency-Key")] string idempotencyKey, CancellationToken ct)
    {
        var result = await _idempotency.ExecuteAsync($"wms.outbound.cancel:{externalOrderNo}", idempotencyKey,
            request, () => _service.CancelAsync(externalOrderNo, request, idempotencyKey, ct), ct);
        return ApiResult.Ok(result, _tenantContext.TraceId);
    }

    [HttpPost("{externalOrderNo}/hold")]
    public async Task<ApiResponse<OutboundAcceptedDto>> Hold(string externalOrderNo,
        [FromHeader(Name = "Idempotency-Key")] string idempotencyKey, CancellationToken ct)
    {
        var result = await _idempotency.ExecuteAsync($"wms.outbound.hold:{externalOrderNo}", idempotencyKey,
            new { externalOrderNo }, () => _service.HoldAsync(externalOrderNo, idempotencyKey, ct), ct);
        return ApiResult.Ok(result, _tenantContext.TraceId);
    }

    [HttpPost("{externalOrderNo}/release")]
    public async Task<ApiResponse<OutboundAcceptedDto>> Release(string externalOrderNo,
        [FromHeader(Name = "Idempotency-Key")] string idempotencyKey, CancellationToken ct)
    {
        var result = await _idempotency.ExecuteAsync($"wms.outbound.release:{externalOrderNo}", idempotencyKey,
            new { externalOrderNo }, () => _service.ReleaseAsync(externalOrderNo, idempotencyKey, ct), ct);
        return ApiResult.Ok(result, _tenantContext.TraceId);
    }

    /// <summary>Extra phase-1 endpoint used to verify allocation + optimistic locking (docs 3.9).</summary>
    [HttpPost("{externalOrderNo}/allocate")]
    public async Task<ApiResponse<OutboundAcceptedDto>> Allocate(string externalOrderNo,
        [FromHeader(Name = "Idempotency-Key")] string idempotencyKey, CancellationToken ct)
    {
        var result = await _idempotency.ExecuteAsync($"wms.outbound.allocate:{externalOrderNo}", idempotencyKey,
            new { externalOrderNo }, () => _service.AllocateAsync(externalOrderNo, idempotencyKey, ct), ct);
        return ApiResult.Ok(result, _tenantContext.TraceId);
    }
}
