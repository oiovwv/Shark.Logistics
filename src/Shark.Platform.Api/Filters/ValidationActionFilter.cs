using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Filters;
using Shark.SharedKernel.Errors;

namespace Shark.Platform.Api.Filters;

/// <summary>A05: DataAnnotations failures become WMS-400-INVALID_REQUEST in the standard envelope.</summary>
public sealed class ValidationActionFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var errors = new List<string>();
        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null || argument is string || argument.GetType().IsPrimitive)
            {
                continue;
            }

            var results = new List<ValidationResult>();
            if (!Validator.TryValidateObject(argument, new ValidationContext(argument), results,
                    validateAllProperties: true))
            {
                errors.AddRange(results.Select(r => r.ErrorMessage ?? "Invalid value."));
            }
        }

        if (errors.Count > 0)
        {
            throw new AppException(ErrorCodes.InvalidRequest, string.Join("; ", errors), 400);
        }

        await next();
    }
}
