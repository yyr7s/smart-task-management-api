using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartTaskManagement.Application.Common.Interfaces;
using SmartTaskManagement.Application.Common.Models;
using SmartTaskManagement.Application.Features.Auth.Dtos;
using SmartTaskManagement.Domain.Entities;
using SmartTaskManagement.Infrastructure.Data;
using SmartTaskManagement.Infrastructure.Data.Entities;

namespace SmartTaskManagement.Infrastructure.Authentication;

public sealed class AuthService : IAuthService
{
    private const string AdminRole = "Admin";
    private const string UserRole = "User";

    private readonly ApplicationDbContext _dbContext;
    private readonly IPasswordHasher _passwordHasher;
    private readonly JwtTokenService _jwtTokenService;
    private readonly JwtSettings _jwtSettings;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        ApplicationDbContext dbContext,
        IPasswordHasher passwordHasher,
        JwtTokenService jwtTokenService,
        IOptions<JwtSettings> jwtSettings,
        ILogger<AuthService> logger)
    {
        _dbContext = dbContext;
        _passwordHasher = passwordHasher;
        _jwtTokenService = jwtTokenService;
        _jwtSettings = jwtSettings.Value;
        _logger = logger;
    }

    public async Task<Result<AuthResponse>> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken = default)
    {
        var email = NormalizeEmail(request.Email);
        var fullName = request.FullName.Trim();

        if (string.IsNullOrWhiteSpace(fullName))
            return Result<AuthResponse>.Failure("Full name is required.");

        if (await _dbContext.Users.AnyAsync(u => u.NormalizedEmail == email, cancellationToken))
            return Result<AuthResponse>.Failure("An account with this email already exists.");

        var isFirstUser = !await _dbContext.Users.AnyAsync(cancellationToken);

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = email,
            NormalizedEmail = email,
            FullName = fullName,
            PasswordHash = _passwordHasher.HashPassword(request.Password),
            Role = isFirstUser ? AdminRole : UserRole,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        // The first account becomes the administrator and joins the seeded
        // tenant. Later registrations each get their own workspace.
        Tenant? tenant = null;
        var isNewTenant = false;
        if (isFirstUser)
            tenant = await _dbContext.Tenants.OrderBy(t => t.CreatedAtUtc).FirstOrDefaultAsync(cancellationToken);

        if (tenant is null)
        {
            var workspaceName = request.WorkspaceName?.Trim();
            if (!string.IsNullOrWhiteSpace(workspaceName))
            {
                if (await _dbContext.Tenants.AnyAsync(t => t.Name == workspaceName, cancellationToken))
                    return Result<AuthResponse>.Failure("A workspace with this name already exists.");
            }
            else
            {
                var basis = fullName.Length > 80 ? fullName[..80] : fullName;
                workspaceName = $"{basis}'s Workspace {user.Id.ToString("N")[..8]}";
            }

            workspaceName = workspaceName.Length > 100 ? workspaceName[..100] : workspaceName;
            tenant = new Tenant(workspaceName, "Personal workspace", user.Id.ToString());
            isNewTenant = true;
        }

        user.TenantId = tenant.Id;

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            if (isNewTenant)
                _dbContext.Tenants.Add(tenant);

            _dbContext.Users.Add(user);
            await _dbContext.SaveChangesAsync(cancellationToken);

            var (response, refreshToken) = CreateTokenSet(user);
            _dbContext.RefreshTokens.Add(refreshToken);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            _logger.LogInformation(
                "Registered local user {UserId} in tenant {TenantId} with role {Role}",
                user.Id, user.TenantId, user.Role);

            return Result<AuthResponse>.Success(response);
        }
        catch (DbUpdateException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogWarning(ex, "Registration failed while saving user {Email}", email);
            return Result<AuthResponse>.Failure("Registration could not be completed. The email may already be in use.");
        }
    }

    public async Task<Result<AuthResponse>> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        var email = NormalizeEmail(request.Email);
        var user = await _dbContext.Users.SingleOrDefaultAsync(u => u.NormalizedEmail == email, cancellationToken);

        if (user is null || !_passwordHasher.VerifyPassword(request.Password, user.PasswordHash))
        {
            _logger.LogWarning("Failed login attempt for email {Email}", email);
            return Result<AuthResponse>.Failure("Invalid email or password.");
        }

        if (!user.IsActive)
            return Result<AuthResponse>.Failure("This account has been disabled.");

        user.LastLoginAtUtc = DateTime.UtcNow;
        var (response, refreshToken) = CreateTokenSet(user);
        _dbContext.RefreshTokens.Add(refreshToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Local user {UserId} signed in", user.Id);
        return Result<AuthResponse>.Success(response);
    }

    public async Task<Result<AuthResponse>> RefreshAsync(
        RefreshTokenRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return Result<AuthResponse>.Failure("Invalid or expired refresh token.");

        var tokenHash = HashRefreshToken(request.RefreshToken);
        var existing = await _dbContext.RefreshTokens
            .Include(t => t.User)
            .SingleOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

        var now = DateTime.UtcNow;
        if (existing is null)
            return Result<AuthResponse>.Failure("Invalid or expired refresh token.");

        if (existing.RevokedAtUtc.HasValue)
        {
            // A revoked token being replayed is a strong signal of token theft.
            // Revoke all remaining sessions for this user.
            var activeTokens = await _dbContext.RefreshTokens
                .Where(t => t.UserId == existing.UserId && t.RevokedAtUtc == null && t.ExpiresAtUtc > now)
                .ToListAsync(cancellationToken);

            foreach (var token in activeTokens)
            {
                token.RevokedAtUtc = now;
                token.RevokedReason = "Refresh token reuse detected";
            }

            if (activeTokens.Count > 0)
                await _dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogWarning("Revoked refresh token reuse detected for user {UserId}", existing.UserId);
            return Result<AuthResponse>.Failure("Invalid or expired refresh token.");
        }

        if (existing.ExpiresAtUtc <= now)
        {
            existing.RevokedAtUtc = now;
            existing.RevokedReason = "Expired";
            await _dbContext.SaveChangesAsync(cancellationToken);
            return Result<AuthResponse>.Failure("Refresh token has expired.");
        }

        if (!existing.User.IsActive)
            return Result<AuthResponse>.Failure("This account has been disabled.");

        var (response, newRefreshToken) = CreateTokenSet(existing.User);
        existing.RevokedAtUtc = now;
        existing.RevokedReason = "Rotated";
        existing.ReplacedByTokenHash = newRefreshToken.TokenHash;
        _dbContext.RefreshTokens.Add(newRefreshToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Refreshed tokens for user {UserId}", existing.UserId);
        return Result<AuthResponse>.Success(response);
    }

    public async Task<Result> LogoutAsync(
        RefreshTokenRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return Result.Success();

        var tokenHash = HashRefreshToken(request.RefreshToken);
        var token = await _dbContext.RefreshTokens
            .SingleOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

        if (token is not null && !token.RevokedAtUtc.HasValue)
        {
            token.RevokedAtUtc = DateTime.UtcNow;
            token.RevokedReason = "Logged out";
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }

    public async Task<UserProfileResponse?> GetProfileAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await _dbContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == userId && u.IsActive, cancellationToken);

        return user is null ? null : ToProfile(user);
    }

    private (AuthResponse Response, RefreshToken Entity) CreateTokenSet(ApplicationUser user)
    {
        var accessToken = _jwtTokenService.CreateAccessToken(user);
        var rawRefreshToken = CreateRefreshTokenValue();
        var refreshExpiresAtUtc = DateTime.UtcNow.AddDays(_jwtSettings.RefreshTokenDays);
        var entity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            TokenHash = HashRefreshToken(rawRefreshToken),
            UserId = user.Id,
            CreatedAtUtc = DateTime.UtcNow,
            ExpiresAtUtc = refreshExpiresAtUtc
        };

        var response = new AuthResponse
        {
            AccessToken = accessToken.Token,
            AccessTokenExpiresAtUtc = accessToken.ExpiresAtUtc,
            RefreshToken = rawRefreshToken,
            RefreshTokenExpiresAtUtc = refreshExpiresAtUtc,
            User = ToProfile(user)
        };

        return (response, entity);
    }

    private static UserProfileResponse ToProfile(ApplicationUser user) => new()
    {
        Id = user.Id,
        Email = user.Email,
        FullName = user.FullName,
        Role = user.Role,
        TenantId = user.TenantId,
        IsActive = user.IsActive
    };

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static string CreateRefreshTokenValue()
    {
        var bytes = RandomNumberGenerator.GetBytes(64);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static string HashRefreshToken(string token)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
