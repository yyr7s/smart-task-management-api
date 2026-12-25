using Microsoft.EntityFrameworkCore;
using SmartTaskManagement.Application.Common.Interfaces;
using SmartTaskManagement.Infrastructure.Data;

namespace SmartTaskManagement.Infrastructure.Repositories;

/// <summary>
/// Validates references to application users without exposing user management to the Application layer.
/// </summary>
public class UserRepository : IUserRepository
{
    private readonly ApplicationDbContext _context;

    public UserRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public Task<bool> IsActiveUserInTenantAsync(
        Guid userId,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        return _context.Users.AnyAsync(
            u => u.Id == userId && u.TenantId == tenantId && u.IsActive,
            cancellationToken);
    }
}
