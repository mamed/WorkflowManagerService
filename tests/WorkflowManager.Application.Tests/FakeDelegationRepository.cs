using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Delegations;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The delegations of the officers of the CMS, in memory: what the platform wrote and
/// what a caller may read back.
/// </summary>
public sealed class FakeDelegationRepository : IDelegationRepository
{
    public Dictionary<Guid, Delegation> Delegations { get; } = [];

    public Task<Delegation?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken)
    {
        if (!Delegations.TryGetValue(id, out var delegation))
        {
            return Task.FromResult<Delegation?>(null);
        }

        // The delegation of another tenant is not this one.
        return Task.FromResult<Delegation?>(
            string.Equals(delegation.TenantId, tenantId, StringComparison.Ordinal)
                ? delegation
                : null);
    }

    public Task<DelegationPage> ListForUserAsync(
        string userId,
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        // The delegations are read in both directions: the ones the caller gives and the
        // ones the caller receives.
        var all = Delegations.Values
            .Where(delegation =>
                string.Equals(delegation.TenantId, tenantId, StringComparison.Ordinal) &&
                (string.Equals(delegation.DelegatorUserId, userId, StringComparison.Ordinal) ||
                 string.Equals(delegation.DelegateUserId, userId, StringComparison.Ordinal)))
            .OrderByDescending(delegation => delegation.CreatedAtUtc)
            .ThenByDescending(delegation => delegation.Id)
            .ToArray();

        return Task.FromResult(new DelegationPage(
            all.Skip(page.Offset).Take(page.PageSize).ToArray(),
            all.Length));
    }

    public Task<IReadOnlyList<Delegation>> ListActiveForDelegateAsync(
        string delegateUserId,
        string tenantId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Delegation> delegations = Delegations.Values
            .Where(delegation =>
                string.Equals(delegation.TenantId, tenantId, StringComparison.Ordinal) &&
                string.Equals(delegation.DelegateUserId, delegateUserId, StringComparison.Ordinal) &&
                delegation.IsActiveAt(now))
            .ToArray();

        return Task.FromResult(delegations);
    }

    public Task AddAsync(Delegation delegation, CancellationToken cancellationToken)
    {
        Delegations[delegation.Id] = delegation;

        return Task.CompletedTask;
    }

    public Task SaveAsync(Delegation delegation, CancellationToken cancellationToken)
    {
        Delegations[delegation.Id] = delegation;

        return Task.CompletedTask;
    }
}
