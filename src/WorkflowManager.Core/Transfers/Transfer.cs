namespace WorkflowManager.Core.Transfers;

/// <summary>
/// A transfer of a correspondence: the item goes from one officer to another, and the
/// row remembers the way it went.
/// </summary>
/// <remarks>
/// The row is the trail of the routing, and it is what the send back is built on: an
/// officer who sends an item back sends it to the officer the last transfer came from.
/// <para>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it, and the names of the tables of the CMS are written down in
/// the CMS itself.
/// </para>
/// </remarks>
public sealed class Transfer
{
    private Transfer(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        TransferKind kind,
        string fromUserId,
        string toUserId,
        string? reason,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        CorrespondenceId = correspondenceId;
        Kind = kind;
        FromUserId = fromUserId;
        ToUserId = toUserId;
        Reason = reason;
        CreatedAtUtc = createdAtUtc;
    }

    /// <summary>The identity of the transfer.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the transfer belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The item that was transferred.</summary>
    public Guid CorrespondenceId { get; }

    /// <summary>The kind of the transfer.</summary>
    public TransferKind Kind { get; }

    /// <summary>The officer the item was with.</summary>
    public string FromUserId { get; }

    /// <summary>The officer the item went to.</summary>
    public string ToUserId { get; }

    /// <summary>
    /// The reason of the transfer, when the officer wrote one.
    /// </summary>
    /// <remarks>
    /// The reason is the free text of the officer, and it is kept with the transfer and
    /// not in the trail: the trail carries the kind, the officer and the moment.
    /// </remarks>
    public string? Reason { get; }

    /// <summary>When the item was transferred.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>
    /// Records a transfer of an item.
    /// </summary>
    /// <param name="id">The identity of the transfer.</param>
    /// <param name="tenantId">The tenant the item belongs to.</param>
    /// <param name="correspondenceId">The item that was transferred.</param>
    /// <param name="kind">The kind of the transfer.</param>
    /// <param name="fromUserId">The officer the item was with.</param>
    /// <param name="toUserId">The officer the item went to.</param>
    /// <param name="reason">The reason of the transfer, when there is one.</param>
    /// <param name="createdAtUtc">When the item was transferred.</param>
    /// <exception cref="ArgumentException">
    /// The transfer names no officer, or it goes from an officer to himself.
    /// </exception>
    public static Transfer Create(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        TransferKind kind,
        string fromUserId,
        string toUserId,
        string? reason,
        DateTimeOffset createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(fromUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(toUserId);

        if (string.Equals(fromUserId.Trim(), toUserId.Trim(), StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "The item cannot be transferred to the officer who holds it.",
                nameof(toUserId));
        }

        return new Transfer(
            id,
            tenantId.Trim(),
            correspondenceId,
            kind,
            fromUserId.Trim(),
            toUserId.Trim(),
            string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            createdAtUtc);
    }

    /// <summary>
    /// Reads a transfer back out of the row it was written on.
    /// </summary>
    public static Transfer Restore(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        TransferKind kind,
        string fromUserId,
        string toUserId,
        string? reason,
        DateTimeOffset createdAtUtc) =>
        new(
            id,
            tenantId,
            correspondenceId,
            kind,
            fromUserId,
            toUserId,
            reason,
            createdAtUtc);
}
