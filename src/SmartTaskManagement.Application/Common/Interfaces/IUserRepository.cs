namespace SmartTaskManagement.Application.Common.Interfaces;

/// <summary>
/// Read-only view of application users used to validate references from other aggregates.
/// </summary>
public interface IUserRepository
{
    /// <summary>
    /// Returns true when the user exists, is active and belongs to the given tenant.
    /// </summary>
    Task<bool> IsActiveUserInTenantAsync(
        Guid userId,
        Guid tenantId,
        CancellationToken cancellationToken = default);
}
