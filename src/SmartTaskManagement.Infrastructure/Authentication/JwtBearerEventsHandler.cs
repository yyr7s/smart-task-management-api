using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartTaskManagement.Infrastructure.Data;

namespace SmartTaskManagement.Infrastructure.Authentication;

/// <summary>
/// Validates local JWTs and ensures the account is still active.
/// </summary>
public sealed class JwtBearerEventsHandler : JwtBearerEvents
{
    private readonly ILogger<JwtBearerEventsHandler> _logger;

    public JwtBearerEventsHandler(ILogger<JwtBearerEventsHandler> logger)
    {
        _logger = logger;
        OnTokenValidated = OnTokenValidatedHandler;
        OnAuthenticationFailed = OnAuthenticationFailedHandler;
        OnChallenge = OnChallengeHandler;
    }

    private async Task OnTokenValidatedHandler(TokenValidatedContext context)
    {
        var userIdClaim = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            context.Fail("Token does not contain a valid user id.");
            return;
        }

        var dbContext = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
        var user = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.IsActive, u.TenantId, u.Role })
            .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

        if (user is null || !user.IsActive)
        {
            context.Fail("User account is inactive or no longer exists.");
            return;
        }

        var tenantClaim = context.Principal?.FindFirstValue("tenantId");
        var roleClaim = context.Principal?.FindFirstValue(ClaimTypes.Role);
        if (!Guid.TryParse(tenantClaim, out var tenantId) ||
            tenantId != user.TenantId ||
            !string.Equals(roleClaim, user.Role, StringComparison.OrdinalIgnoreCase))
        {
            context.Fail("User claims are no longer valid. Please sign in again.");
            return;
        }

        _logger.LogDebug("Local user {UserId} authenticated with a self-hosted JWT", userId);
    }

    private Task OnAuthenticationFailedHandler(AuthenticationFailedContext context)
    {
        _logger.LogWarning(context.Exception, "Local JWT authentication failed");
        return Task.CompletedTask;
    }

    private Task OnChallengeHandler(JwtBearerChallengeContext context)
    {
        _logger.LogWarning(
            "Local JWT challenge: {Error}, {ErrorDescription}",
            context.Error,
            context.ErrorDescription);

        context.HandleResponse();
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;

        // Keep the standard challenge header; the response body is written by the API's
        // status-code-pages handler so every 401 uses the same ProblemDetails contract.
        context.Response.Headers.WWWAuthenticate = "Bearer";

        return Task.CompletedTask;
    }
}
