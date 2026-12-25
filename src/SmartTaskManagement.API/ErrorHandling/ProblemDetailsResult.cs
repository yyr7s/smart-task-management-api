using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace SmartTaskManagement.API.ErrorHandling;

/// <summary>
/// IActionResult that always writes RFC 9457 ProblemDetails as application/problem+json.
/// It bypasses MVC content negotiation on purpose: controllers are annotated with
/// [Produces("application/json")], which would otherwise rewrite the Content-Type of
/// error responses to application/json.
/// </summary>
public sealed class ProblemDetailsResult : IActionResult
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly ProblemDetails _problem;

    public ProblemDetailsResult(ProblemDetails problem)
    {
        _problem = problem;
    }

    public ProblemDetails Problem => _problem;

    public async Task ExecuteResultAsync(ActionContext context)
    {
        var httpContext = context.HttpContext;
        var response = httpContext.Response;

        response.StatusCode = _problem.Status ?? StatusCodes.Status500InternalServerError;
        await response.WriteAsJsonAsync(
            _problem,
            _problem.GetType(),
            SerializerOptions,
            ApiProblemDetails.ContentType,
            httpContext.RequestAborted);
    }
}
