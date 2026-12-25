using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace SmartTaskManagement.API.ErrorHandling;

/// <summary>
/// Last line of defence for unhandled exceptions (registered through AddExceptionHandler and
/// invoked by the framework's UseExceptionHandler middleware). Writes the same ProblemDetails
/// shape as every other error path.
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;
    private readonly IHostEnvironment _environment;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IHostEnvironment environment)
    {
        _logger = logger;
        _environment = environment;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // The client went away; nobody is left to read a response.
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            _logger.LogInformation("Request {Method} {Path} was cancelled by the client.",
                httpContext.Request.Method, httpContext.Request.Path);
            return false;
        }

        var problem = ApiProblemDetails.FromException(httpContext, exception, _environment.IsDevelopment());
        var statusCode = problem.Status ?? StatusCodes.Status500InternalServerError;

        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            _logger.LogError(exception, "Unhandled exception for {Method} {Path} (traceId {TraceId})",
                httpContext.Request.Method, httpContext.Request.Path, httpContext.TraceIdentifier);
        }
        else
        {
            _logger.LogWarning(exception, "Request {Method} {Path} rejected with {StatusCode} (traceId {TraceId})",
                httpContext.Request.Method, httpContext.Request.Path, statusCode, httpContext.TraceIdentifier);
        }

        if (httpContext.Response.HasStarted)
        {
            _logger.LogWarning("Response already started for traceId {TraceId}; cannot write ProblemDetails.",
                httpContext.TraceIdentifier);
            return false;
        }

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(
            problem,
            problem.GetType(),
            options: null,
            contentType: ApiProblemDetails.ContentType,
            cancellationToken: CancellationToken.None);

        return true;
    }
}
