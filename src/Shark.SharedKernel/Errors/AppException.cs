namespace Shark.SharedKernel.Errors;

/// <summary>Business exception rendered by GlobalExceptionMiddleware into the standard envelope.</summary>
public sealed class AppException : Exception
{
    public AppException(string code, string message, int httpStatus = 400, object? details = null)
        : base(message)
    {
        Code = code;
        HttpStatus = httpStatus;
        Details = details;
    }

    public string Code { get; }

    public int HttpStatus { get; }

    public object? Details { get; }

    public static AppException BadRequest(string message, object? details = null) =>
        new(ErrorCodes.InvalidRequest, message, 400, details);

    public static AppException Unauthorized(string message = "Authentication failed.") =>
        new(ErrorCodes.Unauthorized, message, 401);

    public static AppException Forbidden(string message = "No permission for this tenant/owner.") =>
        new(ErrorCodes.Forbidden, message, 403);

    public static AppException NotFound(string message = "Document not found.") =>
        new(ErrorCodes.NotFound, message, 404);

    public static AppException Conflict(string code, string message) => new(code, message, 409);

    public static AppException InvalidState(string message) =>
        new(ErrorCodes.InvalidState, message, 409);

    public static AppException InsufficientStock(string message) =>
        new(ErrorCodes.InsufficientStock, message, 422);
}
