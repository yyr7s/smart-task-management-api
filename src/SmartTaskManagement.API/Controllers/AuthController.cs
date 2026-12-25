using System.Security.Claims;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartTaskManagement.API.Controllers.Base;
using SmartTaskManagement.API.ErrorHandling;
using SmartTaskManagement.API.Models;
using SmartTaskManagement.Application.Common.Interfaces;
using SmartTaskManagement.Application.Features.Auth.Dtos;

namespace SmartTaskManagement.API.Controllers;

/// <summary>
/// Local account registration, login, refresh token rotation and logout.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/auth")]
public sealed class AuthController : ApiControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService)
    {
        _authService = authService;
    }

    /// <summary>
    /// Create a local account. The first registered account becomes Admin and
    /// joins the default tenant; later accounts receive their own workspace.
    /// </summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<AuthResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(
        [FromBody] RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _authService.RegisterAsync(request, cancellationToken);
        if (result.IsSuccess)
        {
            return Created("/api/v1/auth/me", result.Value!, "Registration successful");
        }

        var status = result.Error.Contains("already exists", StringComparison.OrdinalIgnoreCase)
            ? StatusCodes.Status409Conflict
            : StatusCodes.Status400BadRequest;

        return AuthFailure(result.Error, status);
    }

    /// <summary>
    /// Exchange email and password for a short-lived access token and a rotating refresh token.
    /// </summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<AuthResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _authService.LoginAsync(request, cancellationToken);
        return result.IsSuccess
            ? Success(result.Value!, "Login successful")
            : AuthFailure(result.Error, StatusCodes.Status401Unauthorized);
    }

    /// <summary>
    /// Rotate a refresh token. The old token is revoked and cannot be reused.
    /// </summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<AuthResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh(
        [FromBody] RefreshTokenRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _authService.RefreshAsync(request, cancellationToken);
        return result.IsSuccess
            ? Success(result.Value!, "Tokens refreshed")
            : AuthFailure(result.Error, StatusCodes.Status401Unauthorized);
    }

    /// <summary>
    /// Revoke the supplied refresh token.
    /// </summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Logout(
        [FromBody] RefreshTokenRequest request,
        CancellationToken cancellationToken)
    {
        await _authService.LogoutAsync(request, cancellationToken);
        return Success("Logged out successfully");
    }

    /// <summary>
    /// Return the profile of the authenticated local user.
    /// </summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(ApiResponse<UserProfileResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId))
            return AuthFailure("Invalid access token.", StatusCodes.Status401Unauthorized);

        var profile = await _authService.GetProfileAsync(userId, cancellationToken);
        if (profile is null)
            return AuthFailure("User account no longer exists.", StatusCodes.Status401Unauthorized);

        return Success(profile);
    }

    private IActionResult AuthFailure(string message, int statusCode)
    {
        var errorCode = statusCode switch
        {
            StatusCodes.Status401Unauthorized => "UNAUTHORIZED",
            StatusCodes.Status409Conflict => "CONFLICT",
            _ => "AUTH_ERROR"
        };

        var problem = ApiProblemDetails.Create(
            HttpContext,
            statusCode,
            detail: message,
            errorCode: errorCode);

        return problem.ToActionResult();
    }
}
