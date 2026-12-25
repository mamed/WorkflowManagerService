using WorkflowManager.Core.Delegations;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The delegation, between the row of the platform and the row of the domain.
/// </summary>
internal static class DelegationMappings
{
    /// <summary>
    /// The row of the delegation.
    /// </summary>
    public static Delegation ToDomain(this DelegationEntity entity) =>
        Delegation.Restore(
            entity.Id,
            entity.TenantId,
            entity.DelegatorUserId,
            entity.DelegateUserId,
            entity.StartsAtUtc,
            entity.EndsAtUtc,
            entity.RevokedAtUtc,
            entity.RefusalReason,
            entity.CreatedAtUtc);

    /// <summary>
    /// Writes the row of the delegation.
    /// </summary>
    public static void ApplyTo(this Delegation delegation, DelegationEntity entity)
    {
        entity.Id = delegation.Id;
        entity.TenantId = delegation.TenantId;
        entity.DelegatorUserId = delegation.DelegatorUserId;
        entity.DelegateUserId = delegation.DelegateUserId;
        entity.StartsAtUtc = delegation.StartsAtUtc;
        entity.EndsAtUtc = delegation.EndsAtUtc;
        entity.RevokedAtUtc = delegation.RevokedAtUtc;
        entity.RefusalReason = delegation.RefusalReason;
        entity.CreatedAtUtc = delegation.CreatedAtUtc;
    }
}
