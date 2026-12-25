using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The memberships of the callers in the boxes that need one of their own, in memory:
/// what the platform wrote and what a caller may read back.
/// </summary>
public sealed class FakeCorrespondenceMembershipRepository : ICorrespondenceMembershipRepository
{
    public Dictionary<Guid, CorrespondenceMembership> Memberships { get; } = [];

    public Task<CorrespondenceMembership?> FindAsync(
        Guid correspondenceId,
        string userId,
        CorrespondenceMembershipType membershipType,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var membership = this.Memberships.Values.FirstOrDefault(candidate =>
            candidate.MembershipType == membershipType &&
            string.Equals(candidate.TenantId, tenantId, StringComparison.Ordinal) &&
            string.Equals(candidate.UserId, userId, StringComparison.Ordinal) &&
            candidate.CorrespondenceId == correspondenceId);

        return Task.FromResult(membership);
    }

    public Task AddAsync(CorrespondenceMembership membership, CancellationToken cancellationToken)
    {
        this.Memberships[membership.Id] = membership;

        return Task.CompletedTask;
    }

    public Task<bool> RemoveAsync(
        Guid correspondenceId,
        string userId,
        CorrespondenceMembershipType membershipType,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var membership = this.Memberships.Values.FirstOrDefault(candidate =>
            candidate.MembershipType == membershipType &&
            string.Equals(candidate.TenantId, tenantId, StringComparison.Ordinal) &&
            string.Equals(candidate.UserId, userId, StringComparison.Ordinal) &&
            candidate.CorrespondenceId == correspondenceId);

        if (membership is null)
        {
            return Task.FromResult(false);
        }

        this.Memberships.Remove(membership.Id);

        return Task.FromResult(true);
    }
}
