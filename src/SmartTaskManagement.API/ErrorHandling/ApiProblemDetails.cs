using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartTaskManagement.Application.Common.Exceptions;

namespace SmartTaskManagement.API.ErrorHandling;

/// <summary>
/// Builds every error payload the API returns as RFC 9457 ProblemDetails, so that
/// exceptions, validation failures, authentication challenges and infrastructure
/// short-circuits (rate limiting, unknown routes, tenant checks) share one contract:
/// type / title / status / detail / instance + traceId / timestamp / errorCode.
/// </summary>
public static class ApiProblemDetails
{
    public const string ContentType = "application/problem+json";

    // Problem type URIs (RFC 9110 status code sections + RFC 6585 for 429).
    public const string ValidationType = "https://tools.ietf.org/html/rfc7231#section-6.5.1";
    public const string BadRequestType = "https://tools.ietf.org/html/rfc9110#section-15.5.1";
    public const string UnauthorizedType = "https://tools.ietf.org/html/rfc9110#section-15.5.2";
    public const string ForbiddenType = "https://tools.ietf.org/html/rfc9110#section-15.5.4";
    public const string NotFoundType = "https://tools.ietf.org/html/rfc9110#section-15.5.5";
    public const string ConflictType = "https://tools.ietf.org/html/rfc9110#section-15.5.10";
    public const string TooManyRequestsType = "https://tools.ietf.org/html/rfc6585#section-4";
    public const string InternalServerErrorType = "https://tools.ietf.org/html/rfc9110#section-15.6.1";

    /// <summary>
    /// Creates a ProblemDetails for a status code with the common extensions filled in.
    /// </summary>
    public static ProblemDetails Create(
        HttpContext httpContext,
        int statusCode,
        string? detail = null,
        string? title = null,
        string? type = null,
        string? errorCode = null)
    {
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title ?? DefaultTitle(statusCode),
            Detail = detail ?? DefaultDetail(statusCode),
            Type = type ?? DefaultType(statusCode),
            Instance = httpContext.Request.Path
        };

        Decorate(problem, httpContext, errorCode ?? DefaultErrorCode(statusCode));
        return problem;
    }

    /// <summary>
    /// Creates the validation ProblemDetails (same shape as <see cref="ProblemDetails"/> plus "errors").
    /// </summary>
    public static ValidationProblemDetails Validation(
        HttpContext httpContext,
        IDictionary<string, string[]> errors,
        string? detail = null)
    {
        var problem = new ValidationProblemDetails(errors)
        {
            Type = ValidationType,
            Title = "Validation Error",
            Status = StatusCodes.Status400BadRequest,
            Detail = detail ?? "One or more validation errors occurred.",
            Instance = httpContext.Request.Path
        };

        Decorate(problem, httpContext, "VALIDATION_ERROR");
        return problem;
    }

    /// <summary>
    /// Wraps a ProblemDetails into an IActionResult that always writes application/problem+json.
    /// </summary>
    public static ProblemDetailsResult ToActionResult(this ProblemDetails problem) => new(problem);

    /// <summary>
    /// Translates any exception into the unified ProblemDetails contract.
    /// </summary>
    public static ProblemDetails FromException(HttpContext httpContext, Exception exception, bool includeDebugDetails)
    {
        switch (exception)
        {
            case ValidationException validationException:
            {
                var errors = validationException.Errors
                    .GroupBy(e => string.IsNullOrWhiteSpace(e.PropertyName) ? "general" : e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

                var problem = Validation(httpContext, errors, validationException.Message);
                return problem;
            }

            case NotFoundException notFoundException:
            {
                var problem = Create(
                    httpContext,
                    StatusCodes.Status404NotFound,
                    notFoundException.Message,
                    errorCode: notFoundException.ErrorCode,
                    type: NotFoundType);
                problem.Extensions["entityName"] = notFoundException.EntityName;
                problem.Extensions["entityId"] = notFoundException.EntityId;
                return problem;
            }

            case UnauthorizedException unauthorizedException:
                return Create(
                    httpContext,
                    StatusCodes.Status401Unauthorized,
                    unauthorizedException.Message,
                    errorCode: unauthorizedException.ErrorCode,
                    type: UnauthorizedType);

            case ForbiddenException forbiddenException:
                return Create(
                    httpContext,
                    StatusCodes.Status403Forbidden,
                    forbiddenException.Message,
                    errorCode: forbiddenException.ErrorCode,
                    type: ForbiddenType);

            // Optimistic concurrency: two writers changed the same row (xmin / RowVersion mismatch).
            case DbUpdateConcurrencyException:
                return Create(
                    httpContext,
                    StatusCodes.Status409Conflict,
                    "The resource was modified by another request. Reload the latest version and try again.",
                    errorCode: "CONCURRENCY_CONFLICT",
                    type: ConflictType);

            case BadHttpRequestException badRequestException:
                return Create(
                    httpContext,
                    badRequestException.StatusCode,
                    includeDebugDetails ? badRequestException.Message : "The request could not be processed.",
                    errorCode: "BAD_REQUEST");

            case JsonException:
                return Create(
                    httpContext,
                    StatusCodes.Status400BadRequest,
                    "The request body is not valid JSON.",
                    errorCode: "INVALID_JSON",
                    type: BadRequestType);

            default:
            {
                var problem = Create(
                    httpContext,
                    StatusCodes.Status500InternalServerError,
                    "An unexpected error occurred. Please contact support with the traceId.",
                    errorCode: "INTERNAL_SERVER_ERROR",
                    type: InternalServerErrorType);

                if (includeDebugDetails)
                {
                    problem.Extensions["stackTrace"] = exception.ToString();
                    if (exception.InnerException is not null)
                    {
                        problem.Extensions["innerException"] = exception.InnerException.Message;
                    }
                }

                return problem;
            }
        }
    }

    public static string DefaultErrorCode(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "BAD_REQUEST",
        StatusCodes.Status401Unauthorized => "UNAUTHORIZED",
        StatusCodes.Status403Forbidden => "FORBIDDEN",
        StatusCodes.Status404NotFound => "NOT_FOUND",
        StatusCodes.Status405MethodNotAllowed => "METHOD_NOT_ALLOWED",
        StatusCodes.Status406NotAcceptable => "NOT_ACCEPTABLE",
        StatusCodes.Status409Conflict => "CONFLICT",
        StatusCodes.Status413PayloadTooLarge => "PAYLOAD_TOO_LARGE",
        StatusCodes.Status415UnsupportedMediaType => "UNSUPPORTED_MEDIA_TYPE",
        StatusCodes.Status422UnprocessableEntity => "UNPROCESSABLE_CONTENT",
        StatusCodes.Status429TooManyRequests => "RATE_LIMIT_EXCEEDED",
        StatusCodes.Status500InternalServerError => "INTERNAL_SERVER_ERROR",
        StatusCodes.Status503ServiceUnavailable => "SERVICE_UNAVAILABLE",
        _ => "HTTP_ERROR"
    };

    public static string DefaultDetail(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "The request is invalid.",
        StatusCodes.Status401Unauthorized => "Authentication is required to access this resource.",
        StatusCodes.Status403Forbidden => "You do not have permission to access this resource.",
        StatusCodes.Status404NotFound => "The requested resource was not found.",
        StatusCodes.Status405MethodNotAllowed => "The HTTP method is not allowed for this resource.",
        StatusCodes.Status406NotAcceptable => "The requested response content type is not supported.",
        StatusCodes.Status409Conflict => "The request conflicts with the current state of the resource.",
        StatusCodes.Status413PayloadTooLarge => "The request body is too large.",
        StatusCodes.Status415UnsupportedMediaType => "The request media type is not supported.",
        StatusCodes.Status422UnprocessableEntity => "The request could not be processed.",
        StatusCodes.Status429TooManyRequests => "Too many requests. Please try again later.",
        StatusCodes.Status500InternalServerError => "An unexpected error occurred. Please contact support with the traceId.",
        StatusCodes.Status503ServiceUnavailable => "The service is temporarily unavailable. Please try again later.",
        _ => "The request could not be completed."
    };

    public static string DefaultTitle(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "Bad Request",
        StatusCodes.Status401Unauthorized => "Unauthorized",
        StatusCodes.Status403Forbidden => "Forbidden",
        StatusCodes.Status404NotFound => "Not Found",
        StatusCodes.Status405MethodNotAllowed => "Method Not Allowed",
        StatusCodes.Status406NotAcceptable => "Not Acceptable",
        StatusCodes.Status409Conflict => "Conflict",
        StatusCodes.Status413PayloadTooLarge => "Content Too Large",
        StatusCodes.Status415UnsupportedMediaType => "Unsupported Media Type",
        StatusCodes.Status422UnprocessableEntity => "Unprocessable Content",
        StatusCodes.Status429TooManyRequests => "Too Many Requests",
        StatusCodes.Status500InternalServerError => "Internal Server Error",
        StatusCodes.Status503ServiceUnavailable => "Service Unavailable",
        _ => "An error occurred while processing the request."
    };

    public static string DefaultType(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => BadRequestType,
        StatusCodes.Status401Unauthorized => UnauthorizedType,
        StatusCodes.Status403Forbidden => ForbiddenType,
        StatusCodes.Status404NotFound => NotFoundType,
        StatusCodes.Status405MethodNotAllowed => "https://tools.ietf.org/html/rfc9110#section-15.5.6",
        StatusCodes.Status406NotAcceptable => "https://tools.ietf.org/html/rfc9110#section-15.5.7",
        StatusCodes.Status409Conflict => ConflictType,
        StatusCodes.Status413PayloadTooLarge => "https://tools.ietf.org/html/rfc9110#section-15.5.14",
        StatusCodes.Status415UnsupportedMediaType => "https://tools.ietf.org/html/rfc9110#section-15.5.16",
        StatusCodes.Status422UnprocessableEntity => "https://tools.ietf.org/html/rfc9110#section-15.5.21",
        StatusCodes.Status429TooManyRequests => TooManyRequestsType,
        StatusCodes.Status503ServiceUnavailable => "https://tools.ietf.org/html/rfc9110#section-15.6.4",
        _ => InternalServerErrorType
    };

    private static void Decorate(ProblemDetails problem, HttpContext httpContext, string? errorCode)
    {
        problem.Extensions["traceId"] = httpContext.TraceIdentifier;
        problem.Extensions["timestamp"] = DateTime.UtcNow.ToString("O");
        if (!string.IsNullOrWhiteSpace(errorCode))
        {
            problem.Extensions["errorCode"] = errorCode;
        }
    }
}
