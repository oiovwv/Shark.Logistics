using System.ComponentModel.DataAnnotations;

namespace Shark.Platform.Application.Dtos;

// ---------------- Tenant provisioning (A02) ----------------
public sealed class TenantRegistrationRequest
{
    [Required, StringLength(32, MinimumLength = 2)]
    public string TenantCode { get; init; } = string.Empty;

    [Required, StringLength(128)]
    public string TenantName { get; init; } = string.Empty;

    [Required]
    public string DbType { get; init; } = "SqlServer";

    /// <summary>Plain connection string on input only; it is encrypted before it is ever persisted.</summary>
    [Required]
    public string ConnectionString { get; init; } = string.Empty;

    [Required, StringLength(128)]
    public string DatabaseName { get; init; } = string.Empty;

    public string? ContactName { get; init; }
    public string? ContactPhone { get; init; }
    public string ProductVersion { get; init; } = "1.0";
    public IReadOnlyCollection<string> Features { get; init; } = new[] { "WMS" };
}

public sealed record TenantProvisionResponse(
    string TenantCode,
    long TenantDatabaseId,
    string DatabaseName,
    string Status,
    bool MigrationRequired);

// ---------------- Authentication (A06) ----------------
public sealed class LoginRequest
{
    /// <summary>
    /// Only the login endpoint may carry tenantCode: before authentication there is no JWT claim yet.
    /// Business endpoints must NEVER accept a tenant identifier in the body (docs 1.3.2).
    /// </summary>
    [Required, StringLength(32)]
    public string TenantCode { get; init; } = string.Empty;

    [Required, StringLength(64)]
    public string UserName { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 8)]
    public string Password { get; init; } = string.Empty;
}

public sealed record LoginResponse(string AccessToken, string RefreshToken, DateTime ExpiresAtUtc, string TenantCode);

public sealed class RefreshRequest
{
    /// <summary>Authentication entry point only: needed to locate the tenant database before a JWT exists.</summary>
    [Required, StringLength(32)]
    public string TenantCode { get; init; } = string.Empty;

    [Required]
    public string RefreshToken { get; init; } = string.Empty;
}

public sealed class PlatformLoginRequest
{
    [Required, StringLength(64)] public string UserName { get; init; } = string.Empty;
    [Required] public string Password { get; init; } = string.Empty;
}

// ---------------- Master data (B01~B05) ----------------
public sealed class PagedQuery
{
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 200)]
    public int PageSize { get; init; } = 20;
}

public sealed class CreateWarehouseRequest
{
    [Required, StringLength(32)] public string WarehouseCode { get; init; } = string.Empty;
    [Required, StringLength(128)] public string WarehouseName { get; init; } = string.Empty;
    [Required] public string Timezone { get; init; } = "Asia/Shanghai";
    [Required] public string CutOffTime { get; init; } = "16:00";
    public string? Address { get; init; }
}

public sealed record WarehouseDto(long Id, string WarehouseCode, string WarehouseName,
    string Timezone, string CutOffTime, string Status);

public sealed class CreateOwnerRequest
{
    [Required, StringLength(32)] public string OwnerCode { get; init; } = string.Empty;
    [Required, StringLength(128)] public string OwnerName { get; init; } = string.Empty;
    public string? Contact { get; init; }
}

public sealed record OwnerDto(long Id, string OwnerCode, string OwnerName, string Status);

public sealed class CreateProjectRequest
{
    [Required] public long OwnerId { get; init; }
    [Required, StringLength(64)] public string ProjectCode { get; init; } = string.Empty;
    [Required, StringLength(128)] public string ProjectName { get; init; } = string.Empty;
    [Required] public string Channel { get; init; } = "API";
}

public sealed record ProjectDto(long Id, long OwnerId, string ProjectCode, string ProjectName,
    string Channel, string Status);

public sealed class CreateSkuRequest
{
    [Required] public long OwnerId { get; init; }
    [Required, StringLength(64)] public string SkuCode { get; init; } = string.Empty;
    [Required, StringLength(128)] public string SkuName { get; init; } = string.Empty;
    [Required] public string Uom { get; init; } = "EA";
    public string BatchRule { get; init; } = "NONE";
    public string SerialRule { get; init; } = "NONE";
    public int? ShelfLifeDays { get; init; }
}

public sealed record SkuDto(long Id, long OwnerId, string SkuCode, string SkuName,
    string Uom, string BatchRule, string Status);
