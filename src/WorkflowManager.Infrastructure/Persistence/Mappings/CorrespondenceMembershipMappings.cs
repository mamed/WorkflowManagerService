using WorkflowManager.Core.Correspondences;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The membership of a caller in a box of his own, between the row of the platform and
/// the row of the domain.
/// </summary>
internal static class CorrespondenceMembershipMappings
{
    /// <summary>
    /// The row of the membership.
    /// </summary>
    public static CorrespondenceMembership ToDomain(this CorrespondenceMembershipEntity entity)
    {
        if (!CorrespondenceMembershipTypes.TryParse(entity.MembershipType, out var membershipType))
        {
            throw new InvalidOperationException(
                $"The kind of the membership '{entity.MembershipType}' is not known.");
        }

        return CorrespondenceMembership.Restore(
            entity.Id,
            entity.TenantId,
            entity.CorrespondenceId,
            entity.UserId,
            membershipType,
            entity.CreatedAtUtc);
    }

    /// <summary>
    /// Writes the row of the membership.
    /// </summary>
    public static void ApplyTo(this CorrespondenceMembership membership, CorrespondenceMembershipEntity entity)
    {
        entity.Id = membership.Id;
        entity.TenantId = membership.TenantId;
        entity.CorrespondenceId = membership.CorrespondenceId;
        entity.UserId = membership.UserId;
        entity.MembershipType = membership.MembershipType.ToWire();
        entity.CreatedAtUtc = membership.CreatedAtUtc;
    }
}
