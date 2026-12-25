using SmartTaskManagement.Domain.Entities;

namespace SmartTaskManagement.Application.Common.Interfaces;

/// <summary>
/// Tenant-specific repository interface
/// </summary>
public interface ITenantRepository : IRepository<Tenant>
{
    /// <summary>
    /// Get tenant by the tenant ID from the validated JWT claims
    /// </summary>
    Task<Tenant?> GetByTenantClaimAsync(
        string tenantClaim,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Check if tenant name is unique
    /// </summary>
    Task<bool> IsNameUniqueAsync(
        string name,
        Guid? excludeId = null,
        CancellationToken cancellationToken = default);
}
