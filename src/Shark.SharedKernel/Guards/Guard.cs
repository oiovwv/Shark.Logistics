using Shark.SharedKernel.Errors;

namespace Shark.SharedKernel.Guards;

public static class Guard
{
    public static void Ensure(bool condition, string message, string code = ErrorCodes.InvalidRequest)
    {
        if (!condition)
        {
            throw new AppException(code, message, 400);
        }
    }

    public static string NotEmpty(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw AppException.BadRequest($"{fieldName} is required.");
        }

        return value.Trim();
    }

    public static decimal Positive(decimal value, string fieldName)
    {
        if (value <= 0)
        {
            throw AppException.BadRequest($"{fieldName} must be greater than zero.");
        }

        return value;
    }

    public static decimal NonNegative(decimal value, string fieldName)
    {
        if (value < 0)
        {
            throw AppException.BadRequest($"{fieldName} must not be negative.");
        }

        return value;
    }
}
