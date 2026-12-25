using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Transfers;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The transfers of the correspondences, in memory: what the platform wrote and what a
/// caller may read back.
/// </summary>
public sealed class FakeTransferRepository : ITransferRepository
{
    public Dictionary<Guid, Transfer> Transfers { get; } = [];

    public Task<IReadOnlyList<Transfer>> ListAsync(
        Guid correspondenceId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Transfer> transfers = this.Transfers.Values
            .Where(transfer =>
                transfer.CorrespondenceId == correspondenceId &&
                string.Equals(transfer.TenantId, tenantId, StringComparison.Ordinal))
            .OrderByDescending(transfer => transfer.CreatedAtUtc)
            .ThenByDescending(transfer => transfer.Id)
            .ToArray();

        return Task.FromResult(transfers);
    }

    public Task<Transfer?> LastAsync(
        Guid correspondenceId,
        string tenantId,
        CancellationToken cancellationToken) =>
        Task.FromResult(this.Transfers.Values
            .Where(transfer =>
                transfer.CorrespondenceId == correspondenceId &&
                string.Equals(transfer.TenantId, tenantId, StringComparison.Ordinal))
            .OrderByDescending(transfer => transfer.CreatedAtUtc)
            .ThenByDescending(transfer => transfer.Id)
            .FirstOrDefault());

    public Task AddAsync(Transfer transfer, CancellationToken cancellationToken)
    {
        this.Transfers[transfer.Id] = transfer;

        return Task.CompletedTask;
    }
}
