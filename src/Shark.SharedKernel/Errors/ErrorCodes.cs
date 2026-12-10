namespace Shark.SharedKernel.Errors;

/// <summary>Stable error codes from docs 4.8. Never expose stack traces to callers.</summary>
public static class ErrorCodes
{
    public const string InvalidRequest = "WMS-400-INVALID_REQUEST";
    public const string Unauthorized = "WMS-401-UNAUTHORIZED";
    public const string Forbidden = "WMS-403-FORBIDDEN";
    public const string TenantInBodyForbidden = "WMS-403-TENANT_IN_BODY";
    public const string NotFound = "WMS-404-ORDER_NOT_FOUND";
    public const string DuplicateRequest = "WMS-409-DUPLICATE_REQUEST";
    public const string InvalidState = "WMS-409-INVALID_STATE";
    public const string InsufficientStock = "WMS-422-INSUFFICIENT_STOCK";
    public const string OrderLocked = "WMS-423-ORDER_LOCKED";
    public const string RateLimited = "WMS-429-RATE_LIMITED";
    public const string Internal = "WMS-500-INTERNAL";

    // Platform-side extensions (same shape, different prefix).
    public const string PlatformUnauthorized = "PLT-401-UNAUTHORIZED";
    public const string PlatformForbidden = "PLT-403-FORBIDDEN";
    public const string PlatformNotFound = "PLT-404-NOT_FOUND";
    public const string PlatformConflict = "PLT-409-CONFLICT";
    public const string TenantNotResolved = "PLT-400-TENANT_NOT_RESOLVED";
}
