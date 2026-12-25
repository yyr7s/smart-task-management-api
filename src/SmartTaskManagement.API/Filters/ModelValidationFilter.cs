using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SmartTaskManagement.API.ErrorHandling;

namespace SmartTaskManagement.API.Filters;

/// <summary>
/// Kept as an explicit action filter for controllers that opt in through ApiControllerBase.
/// The same ProblemDetails payload is also produced by ApiBehaviorOptions.InvalidModelStateResponseFactory
/// (which runs first for [ApiController] types), so every validation failure looks identical.
/// </summary>
public class ModelValidationFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!context.ModelState.IsValid)
        {
            var errors = context.ModelState
                .Where(x => x.Value?.Errors.Count > 0)
                .ToDictionary(
                    kvp => kvp.Key,
                    kvp => kvp.Value!.Errors.Select(e => e.ErrorMessage).ToArray()
                );

            context.Result = ApiProblemDetails.Validation(context.HttpContext, errors).ToActionResult();
            return;
        }

        await next();
    }
}
