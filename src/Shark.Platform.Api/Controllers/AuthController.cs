using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shark.Platform.Application.Dtos;
using Shark.Platform.Application.Services;
using Shark.SharedKernel.Results;
using Shark.SharedKernel.Tenancy;

namespace Shark.Platform.Api.Controllers;

/// <summary>A06: login / refresh / platform-admin login. These are the only anonymous endpoints.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/v1/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly IAuthService _auth;
    private readonly ITenantContext _tenantContext;

    public AuthController(IAuthService auth, ITenantContext tenantContext)
    {
        _auth = auth;
        _tenantContext = tenantContext;
    }

    [HttpPost("login")]
    public async Task<ApiResponse<LoginResponse>> Login([FromBody] LoginRequest request, CancellationToken ct) =>
        ApiResult.Ok(await _auth.LoginAsync(request, ct), _tenantContext.TraceId);

    [HttpPost("refresh")]
    public async Task<ApiResponse<LoginResponse>> Refresh([FromBody] RefreshRequest request, CancellationToken ct) =>
        ApiResult.Ok(await _auth.RefreshAsync(request, ct), _tenantContext.TraceId);

    [HttpPost("platform/login")]
    public async Task<ApiResponse<LoginResponse>> PlatformLogin(
        [FromBody] PlatformLoginRequest request, CancellationToken ct) =>
        ApiResult.Ok(await _auth.PlatformLoginAsync(request.UserName, request.Password, ct),
            _tenantContext.TraceId);
}
