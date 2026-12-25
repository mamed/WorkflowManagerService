using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The links between the correspondences, in memory: what the platform wrote and what a
/// caller may read back.
/// </summary>
public sealed class FakeCorrespondenceLinkRepository : ICorrespondenceLinkRepository
{
    public Dictionary<Guid, CorrespondenceLink> Links { get; } = [];

    public Task<CorrespondenceLink?> FindAsync(
        Guid correspondenceId,
        Guid linkedCorrespondenceId,
        CorrespondenceLinkType linkType,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var symmetric = linkType is CorrespondenceLinkType.Related;

        var link = this.Links.Values.FirstOrDefault(candidate =>
            candidate.LinkType == linkType &&
            string.Equals(candidate.TenantId, tenantId, StringComparison.Ordinal) &&
            ((candidate.CorrespondenceId == correspondenceId && candidate.LinkedCorrespondenceId == linkedCorrespondenceId) ||
             (symmetric && candidate.CorrespondenceId == linkedCorrespondenceId && candidate.LinkedCorrespondenceId == correspondenceId)));

        return Task.FromResult(link);
    }

    public Task<IReadOnlyList<CorrespondenceLink>> ListAsync(
        Guid correspondenceId,
        string tenantId,
        CorrespondenceLinkType? linkType,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<CorrespondenceLink> links = this.Links.Values
            .Where(link =>
                string.Equals(link.TenantId, tenantId, StringComparison.Ordinal) &&
                (link.CorrespondenceId == correspondenceId || link.LinkedCorrespondenceId == correspondenceId))
            .Where(link => linkType == null || link.LinkType == linkType)
            .OrderByDescending(link => link.CreatedAtUtc)
            .ThenByDescending(link => link.Id)
            .ToArray();

        return Task.FromResult(links);
    }

    public Task<IReadOnlyList<CorrespondenceLink>> OutgoingAsync(
        Guid correspondenceId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<CorrespondenceLink> links = this.Links.Values
            .Where(link =>
                string.Equals(link.TenantId, tenantId, StringComparison.Ordinal) &&
                link.CorrespondenceId == correspondenceId)
            .ToArray();

        return Task.FromResult(links);
    }

    public Task AddAsync(CorrespondenceLink link, CancellationToken cancellationToken)
    {
        this.Links[link.Id] = link;

        return Task.CompletedTask;
    }

    public Task<bool> RemoveAsync(Guid id, string tenantId, CancellationToken cancellationToken)
    {
        if (!this.Links.TryGetValue(id, out var link) ||
            !string.Equals(link.TenantId, tenantId, StringComparison.Ordinal))
        {
            return Task.FromResult(false);
        }

        this.Links.Remove(id);

        return Task.FromResult(true);
    }
}
