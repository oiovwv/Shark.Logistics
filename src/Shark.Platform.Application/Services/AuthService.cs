using Shark.Platform.Application.Abstractions;
using Shark.Platform.Application.Dtos;
using Shark.Platform.Domain.Tenant;
using Shark.SharedKernel.Abstractions;
using Shark.SharedKernel.Clock;
using Shark.SharedKernel.Errors;
using Shark.SharedKernel.Tenancy;

namespace Shark.Platform.Application.Services;

public interface IAuthService
{
    Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken ct = default);

    Task<LoginResponse> RefreshAsync(RefreshRequest request, CancellationToken ct = default);

    /// <summary>Platform operators use a separate entry point and do not enter tenant business databases.</summary>
    Task<LoginResponse> PlatformLoginAsync(string userName, string password, CancellationToken ct = default);
}

/// <summary>
/// A06: PBKDF2 (no MD5), login lockout, rotating refresh tokens, JWT carries tenant_code.
/// </summary>
public sealed class AuthService : IAuthService
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(7);

    private readonly IRepository<SysUser> _users;
    private readonly IPasswordHasher _hasher;
    private readonly IJwtTokenService _jwt;
    private readonly IPermissionService _permissions;
    private readonly ITenantContext _tenantContext;
    private readonly ISystemClock _clock;
    private readonly IControlDatabase _control;

    public AuthService(IRepository<SysUser> users, IPasswordHasher hasher, IJwtTokenService jwt,
        IPermissionService permissions, ITenantContext tenantContext, ISystemClock clock,
        IControlDatabase control)
    {
        _users = users;
        _hasher = hasher;
        _jwt = jwt;
        _permissions = permissions;
        _tenantContext = tenantContext;
        _clock = clock;
        _control = control;
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var user = await _users.FirstOrDefaultAsync(
            u => u.UserName == request.UserName && !u.IsDeleted, ct);

        if (user is null || !_hasher.Verify(request.Password, user.PasswordHash))
        {
            if (user is not null)
            {
                await RegisterFailureAsync(user, ct);
            }

            throw AppException.Unauthorized("Invalid user name or password.");
        }

        if (user.Status != "Active" || (user.LockedUntil is not null && user.LockedUntil > _clock.UtcNow))
        {
            throw new AppException(ErrorCodes.Unauthorized, "Account is locked or disabled.", 423);
        }

        return await IssueAsync(user, ct);
    }

    public async Task<LoginResponse> RefreshAsync(RefreshRequest request, CancellationToken ct = default)
    {
        var hash = _jwt.HashRefreshToken(request.RefreshToken);
        var user = await _users.FirstOrDefaultAsync(
            u => u.RefreshTokenHash == hash && !u.IsDeleted, ct);

        if (user is null || user.RefreshTokenExpiresAt is null || user.RefreshTokenExpiresAt <= _clock.UtcNow)
        {
            throw AppException.Unauthorized("Refresh token is invalid or expired.");
        }

        // Rotation: every refresh invalidates the previous token.
        return await IssueAsync(user, ct);
    }

    public async Task<LoginResponse> PlatformLoginAsync(string userName, string password,
        CancellationToken ct = default)
    {
        var user = await _control.GetPlatformUserAsync(userName, ct);
        if (user is null || user.Status != "Active" || !_hasher.Verify(password, user.PasswordHash))
        {
            if (user is not null)
            {
                var failed = user.FailedLoginCount + 1;
                var until = failed >= MaxFailedAttempts ? _clock.UtcNow.Add(LockDuration) : (DateTime?)null;
                await _control.UpdatePlatformUserLoginStateAsync(user.Id, failed, until, ct);
            }

            throw AppException.Unauthorized("Invalid platform credentials.");
        }

        if (user.LockedUntil is not null && user.LockedUntil > _clock.UtcNow)
        {
            throw new AppException(ErrorCodes.Unauthorized, "Platform account is locked.", 423);
        }

        await _control.UpdatePlatformUserLoginStateAsync(user.Id, 0, null, ct);
        var access = _jwt.CreateAccessToken(user.Id.ToString(), "PLATFORM", true,
            Array.Empty<string>(), Array.Empty<string>());
        return new LoginResponse(access.Token, string.Empty, access.ExpiresAtUtc, "PLATFORM");
    }

    private async Task<LoginResponse> IssueAsync(SysUser user, CancellationToken ct)
    {
        var scopes = await _permissions.LoadScopesAsync(user.Id, ct);
        var access = _jwt.CreateAccessToken(user.Id.ToString(), _tenantContext.TenantCode, false,
            scopes.OwnerIds, scopes.WarehouseIds);

        var refresh = _jwt.NewRefreshToken();
        user.RefreshTokenHash = _jwt.HashRefreshToken(refresh);
        user.RefreshTokenExpiresAt = _clock.UtcNow.Add(RefreshLifetime);
        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        await _users.UpdateAsync(user, ct);

        return new LoginResponse(access.Token, refresh, access.ExpiresAtUtc, _tenantContext.TenantCode);
    }

    private async Task RegisterFailureAsync(SysUser user, CancellationToken ct)
    {
        user.FailedLoginCount += 1;
        user.LockedUntil = user.FailedLoginCount >= MaxFailedAttempts
            ? _clock.UtcNow.Add(LockDuration)
            : null;
        await _users.UpdateAsync(user, ct);
    }
}
