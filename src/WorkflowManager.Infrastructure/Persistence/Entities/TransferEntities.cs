namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// A transfer of a correspondence of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System: the platform stores it
/// and serves it, and the names of the tables of the CMS are written down in the CMS
/// itself. The row remembers the way the item went, and it is what the send back is
/// built on.
/// </remarks>
public sealed class TransferEntity
{
    public Guid Id { get; set; }

    public string TenantId { get; set; } = string.Empty;

    /// <summary>The item that was transferred.</summary>
    public Guid CorrespondenceId { get; set; }

    /// <summary>The kind of the transfer, as the contract of the CMS carries it.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>The officer the item was with.</summary>
    public string FromUserId { get; set; } = string.Empty;

    /// <summary>The officer the item went to.</summary>
    public string ToUserId { get; set; } = string.Empty;

    /// <summary>The reason of the transfer, when the officer wrote one.</summary>
    public string? Reason { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
}
