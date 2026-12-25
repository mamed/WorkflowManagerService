using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The trail of the platform, in memory: the records a reader reads back.
/// </summary>
/// <remarks>
/// The writer and the reader are two fakes of their own: the writer collects what the
/// pipeline writes, and the reader holds what a caller may read back. A test that seeds
/// the reader seeds the history of the item, and a test that reads the writer reads the
/// record of the request under test.
/// </remarks>
public sealed class FakeAuditReader : IAuditReader
{
    /// <summary>The records the trail holds.</summary>
    public List<AuditEvent> Events { get; } = [];

    public Task<IReadOnlyList<AuditEvent>> ListAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<AuditEvent> records = Events
            .Where(record => record.TenantId == tenantId)
            .OrderByDescending(record => record.TimestampUtc)
            .ThenByDescending(record => record.EventId)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToArray();

        return Task.FromResult(records);
    }

    public Task<int> CountAsync(string tenantId, CancellationToken cancellationToken) =>
        Task.FromResult(Events.Count(record => record.TenantId == tenantId));

    public Task<IReadOnlyList<AuditEvent>> ListForResourceAsync(
        ResourceAuditFilter filter,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<AuditEvent> records = Matching(filter)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToArray();

        return Task.FromResult(records);
    }

    public Task<int> CountForResourceAsync(
        ResourceAuditFilter filter,
        CancellationToken cancellationToken) =>
        Task.FromResult(Matching(filter).Count());

    /// <summary>The records the filter names.</summary>
    private IEnumerable<AuditEvent> Matching(ResourceAuditFilter filter) =>
        Events.Where(record =>
            record.TenantId == filter.TenantId &&
            record.ResourceType == filter.ResourceType &&
            record.ResourceId == filter.ResourceId &&
            record.Outcome == filter.Outcome &&
            filter.Actions.Contains(record.Action))
            .OrderByDescending(record => record.TimestampUtc)
            .ThenByDescending(record => record.EventId);
}
