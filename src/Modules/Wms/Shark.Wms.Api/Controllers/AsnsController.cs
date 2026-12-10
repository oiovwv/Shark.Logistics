using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shark.Platform.Application.Abstractions;
using Shark.SharedKernel.Errors;
using Shark.SharedKernel.Results;
using Shark.SharedKernel.Tenancy;
using Shark.Wms.Application.Contracts;
using Shark.Wms.Application.Services;

namespace Shark.Wms.Api.Controllers;

/// <summary>C01~C08 inbound endpoints. Returns are explicitly deferred to phase 2 (docs 5.6).</summary>
[ApiController]
[Authorize]
[Route("api/v1/wms")]
public sealed class AsnsController : ControllerBase
{
    private readonly IInboundService _service;
    private readonly IIdempotencyService _idempotency;
    private readonly ITenantContext _tenantContext;

    public AsnsController(IInboundService service, IIdempotencyService idempotency,
        ITenantContext tenantContext)
    {
        _service = service;
        _idempotency = idempotency;
        _tenantContext = tenantContext;
    }

    [HttpPost("asns")]
    public async Task<ApiResponse<AsnCreatedDto>> CreateAsn(
        [FromBody] CreateAsnRequest request,
        [FromHeader(Name = "Idempotency-Key")] string idempotencyKey, CancellationToken ct)
    {
        var result = await _idempotency.ExecuteAsync("wms.asn.create", idempotencyKey, request,
            () => _service.CreateAsnAsync(request, idempotencyKey, ct), ct);
        return ApiResult.Ok(result, _tenantContext.TraceId);
    }

    [HttpPost("receipts")]
    public async Task<ApiResponse<ReceiptCreatedDto>> Receive(
        [FromBody] CreateReceiptRequest request,
        [FromHeader(Name = "Idempotency-Key")] string idempotencyKey, CancellationToken ct)
    {
        var result = await _idempotency.ExecuteAsync("wms.receipt.create", idempotencyKey, request,
            () => _service.ReceiveAsync(request, idempotencyKey, ct), ct);
        return ApiResult.Ok(result, _tenantContext.TraceId);
    }

    [HttpPost("putaway-tasks")]
    public async Task<ApiResponse<PutawayCreatedDto>> Putaway(
        [FromBody] CreatePutawayRequest request,
        [FromHeader(Name = "Idempotency-Key")] string idempotencyKey, CancellationToken ct)
    {
        var result = await _idempotency.ExecuteAsync("wms.putaway.create", idempotencyKey, request,
            () => _service.PutawayAsync(request, idempotencyKey, ct), ct);
        return ApiResult.Ok(result, _tenantContext.TraceId);
    }

    [HttpPost("returns")]
    public Task<ApiResponse<object>> Returns() =>
        throw new AppException("WMS-501-NOT_IMPLEMENTED",
            "Return inbound is planned for phase 2 (docs 5.6).", 501);
}
