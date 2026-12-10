using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Shark.Platform.Application.Abstractions;
using Shark.Platform.Application.Contracts;

namespace Shark.Platform.Infrastructure.Security;

/// <summary>No hard-coded secret. Secret comes from configuration / secret store and is validated at startup.</summary>
public sealed class JwtOptions
{
    public string Secret { get; set; } = string.Empty;
    public string Issuer { get; set; } = "Shark.Platform";
    public string Audience { get; set; } = "shark.wms";
    public int AccessTokenMinutes { get; set; } = 60;
}

public sealed class JwtTokenService : IJwtTokenService
{
    public const string TenantCodeClaim = ClaimNames.TenantCode;
    public const string PlatformAdminClaim = ClaimNames.PlatformAdmin;
    public const string OwnerScopeClaim = ClaimNames.OwnerScope;
    public const string WarehouseScopeClaim = ClaimNames.WarehouseScope;

    private readonly JwtOptions _options;
    private readonly SigningCredentials _credentials;

    public JwtTokenService(IOptions<JwtOptions> options)
    {
        _options = options.Value;
        if (string.IsNullOrWhiteSpace(_options.Secret) || Encoding.UTF8.GetByteCount(_options.Secret) < 32)
        {
            throw new InvalidOperationException(
                "Jwt:Secret must be configured with at least 32 bytes. Never hard-code it in source.");
        }

        _credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Secret)),
            SecurityAlgorithms.HmacSha256);
    }

    public AccessToken CreateAccessToken(string subject, string tenantCode, bool isPlatformAdmin,
        IReadOnlyCollection<string> ownerScopes, IReadOnlyCollection<string> warehouseScopes)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, subject),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new(TenantCodeClaim, tenantCode),
            new(PlatformAdminClaim, isPlatformAdmin ? "true" : "false"),
            new(OwnerScopeClaim, string.Join(',', ownerScopes)),
            new(WarehouseScopeClaim, string.Join(',', warehouseScopes))
        };

        var expires = DateTime.UtcNow.AddMinutes(_options.AccessTokenMinutes);
        var token = new JwtSecurityToken(_options.Issuer, _options.Audience, claims,
            notBefore: DateTime.UtcNow, expires: expires, signingCredentials: _credentials);

        return new AccessToken(new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    public string NewRefreshToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public string HashRefreshToken(string refreshToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));
}
