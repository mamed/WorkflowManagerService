using WorkflowManager.Core.Transfers;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The transfer of a correspondence, between the row of the platform and the aggregate
/// of the domain.
/// </summary>
internal static class TransferMappings
{
    /// <summary>
    /// The aggregate of the row.
    /// </summary>
    public static Transfer ToDomain(this TransferEntity entity)
    {
        if (!TransferKinds.TryParse(entity.Kind, out var kind))
        {
            throw new InvalidOperationException(
                $"The kind of the transfer '{entity.Kind}' is not known.");
        }

        return Transfer.Restore(
            entity.Id,
            entity.TenantId,
            entity.CorrespondenceId,
            kind,
            entity.FromUserId,
            entity.ToUserId,
            entity.Reason,
            entity.CreatedAtUtc);
    }

    /// <summary>
    /// Writes the aggregate on the row.
    /// </summary>
    public static void ApplyTo(this Transfer transfer, TransferEntity entity)
    {
        entity.Id = transfer.Id;
        entity.TenantId = transfer.TenantId;
        entity.CorrespondenceId = transfer.CorrespondenceId;
        entity.Kind = transfer.Kind.ToWire();
        entity.FromUserId = transfer.FromUserId;
        entity.ToUserId = transfer.ToUserId;
        entity.Reason = transfer.Reason;
        entity.CreatedAtUtc = transfer.CreatedAtUtc;
    }
}
