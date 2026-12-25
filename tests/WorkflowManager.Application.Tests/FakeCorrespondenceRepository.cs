using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The correspondences of the CMS, in memory: what the platform wrote and what a caller
/// may read back.
/// </summary>
public sealed class FakeCorrespondenceRepository : ICorrespondenceRepository
{
    public Dictionary<Guid, Correspondence> Correspondences { get; } = [];

    /// <summary>The writes the store was asked for, so a test can see that they happened.</summary>
    public int Writes { get; private set; }

    public Task<Correspondence?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken)
    {
        if (!Correspondences.TryGetValue(id, out var correspondence))
        {
            return Task.FromResult<Correspondence?>(null);
        }

        // The item of another tenant is not this one.
        return Task.FromResult<Correspondence?>(
            string.Equals(correspondence.TenantId, tenantId, StringComparison.Ordinal)
                ? correspondence
                : null);
    }

    public Task<Correspondence?> FindByPlaceholderAsync(
        Guid draftPlaceholder,
        string tenantId,
        CancellationToken cancellationToken) =>
        Task.FromResult<Correspondence?>(Correspondences.Values
            .FirstOrDefault(correspondence =>
                correspondence.DraftPlaceholder == draftPlaceholder &&
                string.Equals(correspondence.TenantId, tenantId, StringComparison.Ordinal)));

    public Task<IReadOnlyDictionary<Guid, CorrespondenceClassification>> ClassificationsAsync(
        IReadOnlyCollection<Guid> ids,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var levels = new Dictionary<Guid, CorrespondenceClassification>();

        foreach (var id in ids)
        {
            var correspondence = Correspondences.TryGetValue(id, out var found) ? found : null;

            if (correspondence is not null &&
                string.Equals(correspondence.TenantId, tenantId, StringComparison.Ordinal))
            {
                levels[id] = correspondence.Classification;
            }
        }

        return Task.FromResult<IReadOnlyDictionary<Guid, CorrespondenceClassification>>(levels);
    }

    public Task AddAsync(Correspondence correspondence, CancellationToken cancellationToken)
    {
        Correspondences[correspondence.Id] = correspondence;
        Writes++;

        return Task.CompletedTask;
    }

    public Task SaveAsync(Correspondence correspondence, CancellationToken cancellationToken)
    {
        Correspondences[correspondence.Id] = correspondence;
        Writes++;

        return Task.CompletedTask;
    }

    public Task<int> CountInBoxAsync(
        CorrespondenceBoxFilter filter,
        CancellationToken cancellationToken) =>
        Task.FromResult(ItemsOf(filter).Count());

    public Task<CorrespondenceBoxPage> PageInBoxAsync(
        CorrespondenceBoxFilter filter,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var items = ItemsOf(filter)
            .OrderByDescending(correspondence => correspondence.CreatedAtUtc)
            .ThenByDescending(correspondence => correspondence.Id)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToArray();

        return Task.FromResult(new CorrespondenceBoxPage(items, ItemsOf(filter).Count()));
    }

    /// <summary>
    /// The items of the box of the caller, as the store computes them.
    /// </summary>
    private IEnumerable<Correspondence> ItemsOf(CorrespondenceBoxFilter filter) =>
        Correspondences.Values
            .Where(correspondence =>
                string.Equals(correspondence.TenantId, filter.TenantId, StringComparison.Ordinal) &&
                string.Equals(correspondence.HolderUserId, filter.HolderUserId, StringComparison.Ordinal) &&
                correspondence.BelongsTo(filter.Box) &&
                filter.Allows(correspondence.Classification));
}
