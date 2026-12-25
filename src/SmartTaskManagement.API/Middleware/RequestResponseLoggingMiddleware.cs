using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SmartTaskManagement.API.Middleware;

public class RequestResponseLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestResponseLoggingMiddleware> _logger;

    public RequestResponseLoggingMiddleware(
        RequestDelegate next,
        ILogger<RequestResponseLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Skip logging for health checks and swagger
        if (context.Request.Path.StartsWithSegments("/health") ||
            context.Request.Path.StartsWithSegments("/swagger") ||
            context.Request.Path.StartsWithSegments("/hangfire"))
        {
            await _next(context);
            return;
        }

        var sensitivePath = IsSensitivePath(context.Request.Path);

        // Log request (auth request/response bodies carry credentials and tokens)
        var request = await FormatRequest(context.Request, sensitivePath);
        _logger.LogInformation("HTTP Request: {Method} {Path} {QueryString} {Body}",
            context.Request.Method,
            context.Request.Path,
            context.Request.QueryString,
            request);

        // Copy original response body stream
        var originalBodyStream = context.Response.Body;
        
        using var responseBody = new MemoryStream();
        context.Response.Body = responseBody;

        var startTime = DateTime.UtcNow;

        try
        {
            await _next(context);
        }
        finally
        {
            // Log response
            var response = await FormatResponse(context.Response, sensitivePath);
            var duration = DateTime.UtcNow - startTime;
            
            _logger.LogInformation("HTTP Response: {StatusCode} {ContentType} in {Duration}ms - {Body}",
                context.Response.StatusCode,
                context.Response.ContentType,
                duration.TotalMilliseconds,
                response);

            // Copy the response body to the original stream
            await responseBody.CopyToAsync(originalBodyStream);
            context.Response.Body = originalBodyStream;
        }
    }

    private static bool IsSensitivePath(PathString path)
        => path.StartsWithSegments("/api/v1/auth") || path.StartsWithSegments("/api/auth");

    private static async Task<string> FormatRequest(HttpRequest request, bool sensitivePath)
    {
        request.EnableBuffering();
        
        var body = string.Empty;
        
        // Never log credentials or tokens for auth endpoints.
        if (!sensitivePath)
        {
            using var reader = new StreamReader(
                request.Body,
                Encoding.UTF8,
                detectEncodingFromByteOrderMarks: false,
                leaveOpen: true);
            
            body = RedactSensitiveJson(await reader.ReadToEndAsync());
            request.Body.Position = 0;
        }

        // Mask sensitive headers
        var headers = request.Headers
            .Where(h => !IsSensitiveHeader(h.Key))
            .ToDictionary(h => h.Key, h => h.Value.ToString());

        return JsonSerializer.Serialize(new
        {
            Headers = headers,
            Body = body
        });
    }

    private static async Task<string> FormatResponse(HttpResponse response, bool sensitivePath)
    {
        response.Body.Seek(0, SeekOrigin.Begin);
        
        string body;
        
        // Don't log large responses or binary data
        if (sensitivePath)
        {
            body = "[redacted]";
        }
        else if (response.ContentType?.Contains("application/json") == true && 
            response.Body.Length < 1024 * 10) // 10KB limit
        {
            using var reader = new StreamReader(response.Body, leaveOpen: true);
            body = RedactSensitiveJson(await reader.ReadToEndAsync());
            response.Body.Seek(0, SeekOrigin.Begin);
        }
        else
        {
            body = $"[{response.ContentType} - {response.Body.Length} bytes]";
        }

        return JsonSerializer.Serialize(new
        {
            StatusCode = response.StatusCode,
            ContentType = response.ContentType,
            Body = body
        });
    }

    private static bool IsSensitiveHeader(string headerName)
    {
        var sensitiveHeaders = new[]
        {
            "Authorization",
            "Cookie",
            "Set-Cookie",
            "X-Api-Key",
            "X-Auth-Token"
        };

        return sensitiveHeaders.Any(h => 
            headerName.Equals(h, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Masks common secret fields in JSON request/response bodies before they are logged.
    /// </summary>
    private static string RedactSensitiveJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return json;

        try
        {
            var node = JsonNode.Parse(json);
            if (node is null)
                return json;

            RedactNode(node);
            return node.ToJsonString();
        }
        catch (JsonException)
        {
            // Non-JSON bodies are left as-is.
            return json;
        }
    }

    private static void RedactNode(JsonNode node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var property in obj.ToList())
                {
                    if (IsSensitiveField(property.Key))
                    {
                        obj[property.Key] = "***";
                    }
                    else if (property.Value is not null)
                    {
                        RedactNode(property.Value);
                    }
                }
                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    if (item is not null)
                        RedactNode(item);
                }
                break;
        }
    }

    private static bool IsSensitiveField(string name)
        => name.Contains("password", StringComparison.OrdinalIgnoreCase)
           || name.Contains("token", StringComparison.OrdinalIgnoreCase)
           || name.Contains("secret", StringComparison.OrdinalIgnoreCase)
           || name.Equals("signingKey", StringComparison.OrdinalIgnoreCase);
}

public static class RequestResponseLoggingMiddlewareExtensions
{
    public static IApplicationBuilder UseRequestResponseLogging(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<RequestResponseLoggingMiddleware>();
    }
}
