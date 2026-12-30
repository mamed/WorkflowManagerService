using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Correspondences;

/// <summary>
/// A correspondence of the CMS: the central aggregate of the system.
/// </summary>
/// <remarks>
/// The item carries a placeholder instead of a reference number while it is a draft: the
/// number of the sequence of the CMS is taken once, on submit, and it never changes
/// afterwards. The level of the item never goes down either: the effective level is the
/// maximum of the level the item carries and the level that was asked for.
/// <para>
/// The rules of the aggregate are the rules of Annex A: a draft is submitted, and nothing
/// else moves the item from <see cref="CorrespondenceState.Draft"/>.
/// </para>
/// </remarks>
public sealed class Correspondence
{
    private Correspondence(
        Guid id,
        string tenantId,
        string holderUserId,
        string createdByUserId,
        CorrespondenceType type,
        CorrespondenceState state,
        CorrespondenceClassification classification,
        string subject,
        string? body,
        string? correspondentName,
        Guid? correspondentId,
        Guid? templateId,
        DateTimeOffset? dueAtUtc,
        Guid draftPlaceholder,
        string? refNumber,
        bool isHidden,
        DateTimeOffset? hiddenUntilUtc,
        DateTimeOffset? firstViewAtUtc,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        int version)
    {
        Id = id;
        TenantId = tenantId;
        HolderUserId = holderUserId;
        CreatedByUserId = createdByUserId;
        Type = type;
        State = state;
        Classification = classification;
        Subject = subject;
        Body = body;
        CorrespondentName = correspondentName;
        CorrespondentId = correspondentId;
        TemplateId = templateId;
        DueAtUtc = dueAtUtc;
        DraftPlaceholder = draftPlaceholder;
        RefNumber = refNumber;
        IsHidden = isHidden;
        HiddenUntilUtc = hiddenUntilUtc;
        FirstViewAtUtc = firstViewAtUtc;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
        Version = version;
    }

    /// <summary>The identity of the item.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the item belongs to. It comes from the token of the caller.</summary>
    public string TenantId { get; }

    /// <summary>The user who holds the item now.</summary>
    public string HolderUserId { get; private set; }

    /// <summary>The user who created the item.</summary>
    public string CreatedByUserId { get; }

    /// <summary>The kind of the item.</summary>
    public CorrespondenceType Type { get; }

    /// <summary>The state of the item in the lifecycle of Annex A.</summary>
    public CorrespondenceState State { get; private set; }

    /// <summary>The effective level of the item.</summary>
    public CorrespondenceClassification Classification { get; private set; }

    /// <summary>The subject of the item.</summary>
    public string Subject { get; private set; }

    /// <summary>The body of the item.</summary>
    public string? Body { get; private set; }

    /// <summary>The name of the correspondent, as it was given.</summary>
    public string? CorrespondentName { get; private set; }

    /// <summary>The identity of the correspondent, when it is known.</summary>
    public Guid? CorrespondentId { get; private set; }

    /// <summary>The approved template the item started from.</summary>
    public Guid? TemplateId { get; private set; }

    /// <summary>
    /// The deadline of the item. It is stored at the registration and it is never derived
    /// at read time.
    /// </summary>
    public DateTimeOffset? DueAtUtc { get; private set; }

    /// <summary>
    /// The placeholder of the draft: a value that is not of the sequence and never burns
    /// one.
    /// </summary>
    public Guid DraftPlaceholder { get; }

    /// <summary>
    /// The reference number of the item. It is empty while the item is a draft, and it
    /// never changes once it is there.
    /// </summary>
    public string? RefNumber { get; private set; }

    /// <summary>Whether the item is hidden from the boxes of its holder.</summary>
    public bool IsHidden { get; private set; }

    /// <summary>When the hidden item comes back, if it is hidden.</summary>
    public DateTimeOffset? HiddenUntilUtc { get; private set; }

    /// <summary>When the holder opened the item for the first time.</summary>
    public DateTimeOffset? FirstViewAtUtc { get; private set; }

    /// <summary>When the item was created.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>When the item was changed for the last time.</summary>
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>
    /// The version of the item. It is the tag the caller sends back in <c>If-Match</c>.
    /// </summary>
    public int Version { get; private set; }

    /// <summary>
    /// Whether the item leaves the organisation and is therefore signed before it goes.
    /// </summary>
    /// <remarks>
    /// An incoming item is worked on by the organisation and is sent without a signature;
    /// the other kinds leave it, and a decree is a signed document by nature.
    /// </remarks>
    public bool RequiresSignature =>
        Type is CorrespondenceType.Outgoing or CorrespondenceType.Circular or CorrespondenceType.Decree;

    /// <summary>
    /// Creates the draft of an item.
    /// </summary>
    public static Correspondence Create(
        Guid id,
        string tenantId,
        string holderUserId,
        string createdByUserId,
        CorrespondenceType type,
        string subject,
        string? body,
        CorrespondenceClassification classification,
        string? correspondentName,
        Guid? correspondentId,
        Guid? templateId,
        DateTimeOffset? dueAtUtc,
        DateTimeOffset createdAtUtc) =>
        new(
            id,
            tenantId,
            holderUserId,
            createdByUserId,
            type,
            CorrespondenceState.Draft,
            classification,
            subject,
            body,
            correspondentName,
            correspondentId,
            templateId,
            dueAtUtc,
            // The placeholder is not of the sequence: a draft never burns a number, and
            // the same placeholder always yields the same number when it is submitted.
            Guid.NewGuid(),
            refNumber: null,
            isHidden: false,
            hiddenUntilUtc: null,
            firstViewAtUtc: null,
            createdAtUtc,
            createdAtUtc,
            version: 1);

    /// <summary>
    /// Reads an item back out of the row it was written on.
    /// </summary>
    /// <remarks>
    /// The factory is not a way to create an item: it is the way to read one, and it
    /// keeps the state of the row, so a read item carries the state it was written with.
    /// </remarks>
    public static Correspondence Restore(
        Guid id,
        string tenantId,
        string holderUserId,
        string createdByUserId,
        CorrespondenceType type,
        CorrespondenceState state,
        CorrespondenceClassification classification,
        string subject,
        string? body,
        string? correspondentName,
        Guid? correspondentId,
        Guid? templateId,
        DateTimeOffset? dueAtUtc,
        Guid draftPlaceholder,
        string? refNumber,
        bool isHidden,
        DateTimeOffset? hiddenUntilUtc,
        DateTimeOffset? firstViewAtUtc,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        int version) =>
        new(
            id,
            tenantId,
            holderUserId,
            createdByUserId,
            type,
            state,
            classification,
            subject,
            body,
            correspondentName,
            correspondentId,
            templateId,
            dueAtUtc,
            draftPlaceholder,
            refNumber,
            isHidden,
            hiddenUntilUtc,
            firstViewAtUtc,
            createdAtUtc,
            updatedAtUtc,
            version);

    /// <summary>
    /// Whether the item is a draft and may therefore be submitted.
    /// </summary>
    public bool IsDraft => State is CorrespondenceState.Draft;

    /// <summary>
    /// Whether the item is in the given box of its holder.
    /// </summary>
    /// <remarks>
    /// The box of an item follows its state, and the hidden box follows the flag: an item
    /// that is hidden leaves the other boxes of its holder and appears in the hidden one,
    /// and its state does not change (Annex A).
    /// </remarks>
    public bool BelongsTo(CorrespondenceBox box)
    {
        var rule = CorrespondenceBoxRules.Of(box);

        if (rule.IsMembershipBox)
        {
            // The two boxes that need a membership of their own hold the items of the
            // memberships of the caller, and the state of the item does not decide them.
            return false;
        }

        if (rule.RequiresHidden)
        {
            // The hidden box holds the items that are hidden, whatever their state is.
            return IsHidden;
        }

        if (rule.ExcludesHidden && IsHidden)
        {
            return false;
        }

        return rule.States.Contains(State);
    }

    /// <summary>
    /// Submits the draft: the number of the sequence is taken here and never before.
    /// </summary>
    /// <exception cref="DomainConflictException">
    /// The item is not a draft anymore, or it carries a number already.
    /// </exception>
    public void Submit(string refNumber, DateTimeOffset submittedAtUtc)
    {
        if (State is not CorrespondenceState.Draft)
        {
            throw new DomainConflictException(
                $"The correspondence is in the state '{State.ToWire()}' and cannot be submitted.");
        }

        if (string.IsNullOrWhiteSpace(refNumber))
        {
            throw new DomainConflictException("The correspondence cannot be submitted without a reference number.");
        }

        RefNumber = refNumber;
        State = RequiresSignature ? CorrespondenceState.PendingSignature : CorrespondenceState.InProgress;
        UpdatedAtUtc = submittedAtUtc;
        Version++;
    }

    /// <summary>
    /// Routes the item to another officer: the holder changes, and the item is worked on
    /// by its new holder.
    /// </summary>
    /// <remarks>
    /// The rules of the routing are the rules of the aggregate: a draft is submitted
    /// before it is routed, and an item that is closed or that left the organisation is
    /// not routed anymore. The level of the item never goes down because of a transfer
    /// (§4.5): the item goes to another officer of the same authority, and the officer
    /// who receives it may not see less of it than the officer who sent it.
    /// </remarks>
    /// <param name="toUserId">The officer the item goes to.</param>
    /// <param name="changedAtUtc">When the item was routed.</param>
    /// <exception cref="DomainConflictException">
    /// The item may not be routed: it is a draft, it is closed, it left the
    /// organisation, or it is already with that officer.
    /// </exception>
    public void TransferTo(string toUserId, DateTimeOffset changedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(toUserId))
        {
            throw new ArgumentException("The item cannot be routed to nobody.", nameof(toUserId));
        }

        if (IsDraft)
        {
            throw new DomainConflictException(
                "The correspondence is a draft and cannot be routed: it has to be submitted first.");
        }

        if (State is CorrespondenceState.Archived or CorrespondenceState.Dispatched)
        {
            throw new DomainConflictException(
                $"The correspondence is in the state '{State.ToWire()}' and cannot be routed anymore.");
        }

        var target = toUserId.Trim();

        if (string.Equals(HolderUserId, target, StringComparison.Ordinal))
        {
            throw new DomainConflictException("The correspondence is already with that officer.");
        }

        HolderUserId = target;
        State = CorrespondenceState.InProgress;
        UpdatedAtUtc = changedAtUtc;
        Version++;
    }

    /// <summary>
    /// Signs the item: the officer who holds it puts his signature on it.
    /// </summary>
    /// <remarks>
    /// The rule of Annex A: the item waits for a signature in <c>PendingSignature</c> and
    /// is worked on in <c>InProgress</c>, and the signature takes it to <c>Signed</c>.
    /// Only the officer who holds the item signs it — the signature is his, and the item
    /// is with him.
    /// <para>
    /// The **PIN** is not the rule of this method: it is the factor of the caller, and the
    /// backend-for-frontend owns it (D-24). The route of the platform is reached by the
    /// backend-for-frontend alone, and it is called only after the PIN was answered.
    /// </para>
    /// </remarks>
    /// <param name="signedByUserId">The officer who signs the item.</param>
    /// <param name="signedAtUtc">When the item was signed.</param>
    /// <exception cref="DomainConflictException">
    /// The item may not be signed: it is not waiting for a signature anymore, it is
    /// already signed or sent, or the caller does not hold it.
    /// </exception>
    public void Sign(string signedByUserId, DateTimeOffset signedAtUtc)
    {
        if (State is not (CorrespondenceState.PendingSignature or CorrespondenceState.InProgress))
        {
            throw new DomainConflictException(
                $"The correspondence is in the state '{State.ToWire()}' and cannot be signed.");
        }

        if (!string.Equals(HolderUserId, signedByUserId, StringComparison.Ordinal))
        {
            throw new DomainConflictException(
                "Only the officer who holds the correspondence may sign it.");
        }

        State = CorrespondenceState.Signed;
        UpdatedAtUtc = signedAtUtc;
        Version++;
    }

    /// <summary>
    /// Signs the item and sends it in one write: the item goes straight to
    /// <c>Sent</c>.
    /// </summary>
    /// <remarks>
    /// The rule of Annex A: <c>Sign &amp; Send</c> leaves for <c>Sent</c> from
    /// <c>PendingSignature</c>, from <c>InProgress</c> and from <c>Signed</c>. An item
    /// that is not signed yet is **signed on the way** — the trail carries the signature
    /// and the sending, in that order — and an item that is signed already is sent
    /// without a new signature.
    /// <para>
    /// The double submit sends **once**: the item is in <c>Sent</c> after the first
    /// write, and a second write finds an item that may not be sent anymore.
    /// </para>
    /// </remarks>
    /// <param name="signedByUserId">The officer who signs and sends the item.</param>
    /// <param name="sentAtUtc">When the item was sent.</param>
    /// <exception cref="DomainConflictException">
    /// The item may not be sent: it is a draft, it left the organisation, it is archived,
    /// or the caller does not hold it.
    /// </exception>
    public void SignAndSend(string signedByUserId, DateTimeOffset sentAtUtc)
    {
        if (State is not (CorrespondenceState.PendingSignature or CorrespondenceState.InProgress or CorrespondenceState.Signed))
        {
            throw new DomainConflictException(
                $"The correspondence is in the state '{State.ToWire()}' and cannot be sent.");
        }

        if (!string.Equals(HolderUserId, signedByUserId, StringComparison.Ordinal))
        {
            throw new DomainConflictException(
                "Only the officer who holds the correspondence may sign and send it.");
        }

        State = CorrespondenceState.Sent;
        UpdatedAtUtc = sentAtUtc;
        Version++;
    }

    /// <summary>
    /// Dispatches the item: it leaves the organisation (Annex A:
    /// <c>Sent | Signed → Dispatch</c>).
    /// </summary>
    /// <remarks>
    /// The rule of Annex A: the dispatch leaves for <c>Dispatched</c> from <c>Sent</c>
    /// and from <c>Signed</c> — an item that is signed already and was never sent may
    /// go straight out. An item that is a draft, that is being worked on, that left the
    /// organisation already or that is archived may not be dispatched.
    /// <para>
    /// The dispatch is the act of the officer who holds the item, and only of him: the
    /// officer the item was copied on and the one who watches it do not let an item
    /// leave.
    /// </para>
    /// </remarks>
    /// <param name="dispatchedByUserId">The officer who dispatches the item.</param>
    /// <param name="dispatchedAtUtc">When the item was dispatched.</param>
    /// <exception cref="DomainConflictException">
    /// The item may not be dispatched: it did not leave the organisation yet, it left it
    /// already, it is archived, or the caller does not hold it.
    /// </exception>
    public void Dispatch(string dispatchedByUserId, DateTimeOffset dispatchedAtUtc)
    {
        if (State is not (CorrespondenceState.Sent or CorrespondenceState.Signed))
        {
            throw new DomainConflictException(
                $"The correspondence is in the state '{State.ToWire()}' and cannot be dispatched.");
        }

        if (!string.Equals(HolderUserId, dispatchedByUserId, StringComparison.Ordinal))
        {
            throw new DomainConflictException(
                "Only the officer who holds the correspondence may dispatch it.");
        }

        State = CorrespondenceState.Dispatched;
        UpdatedAtUtc = dispatchedAtUtc;
        Version++;
    }

    /// <summary>
    /// Whether the item may be taken back: it is active, and nobody has read it yet.
    /// </summary>
    /// <remarks>
    /// The rule of Annex A: the recall is refused as soon as the item has been opened
    /// once, and a draft or an archived item is not active at all.
    /// </remarks>
    public bool IsRecallable =>
        State is CorrespondenceState.PendingSignature
            or CorrespondenceState.InProgress
            or CorrespondenceState.Signed
            or CorrespondenceState.Sent
            or CorrespondenceState.Dispatched
        && FirstViewAtUtc is null;

    /// <summary>
    /// Whether the caller may open the item for the first time.
    /// </summary>
    /// <remarks>
    /// The first view is the opening of the item by the officer who holds it, and it is
    /// not the officer who created it: an officer reading his own item before he sends
    /// it does not stop a later recall, and only the officer the item was routed to can
    /// be the one who saw it.
    /// </remarks>
    public bool CanBeFirstViewedBy(string userId) =>
        !string.IsNullOrWhiteSpace(userId)
        && FirstViewAtUtc is null
        && State is not CorrespondenceState.Draft
        && string.Equals(HolderUserId, userId, StringComparison.Ordinal)
        && !string.Equals(CreatedByUserId, userId, StringComparison.Ordinal);

    /// <summary>
    /// Prepares the recall of the item: it says what the row must still hold for the
    /// recall to be allowed, and what it will hold afterwards.
    /// </summary>
    /// <remarks>
    /// The item is not moved here. It is moved when the store has written the row, so a
    /// recall that loses the race against a read leaves the item exactly as it was.
    /// </remarks>
    /// <param name="toUserId">The officer the item goes back to.</param>
    /// <param name="recalledAtUtc">When the item was taken back.</param>
    /// <exception cref="DomainConflictException">
    /// The item may not be recalled: it is a draft, it is archived, or it has been read.
    /// </exception>
    public CorrespondenceRecallCommand PrepareRecall(string toUserId, DateTimeOffset recalledAtUtc)
    {
        if (string.IsNullOrWhiteSpace(toUserId))
        {
            throw new ArgumentException("The correspondence cannot be recalled to nobody.", nameof(toUserId));
        }

        if (!IsRecallable)
        {
            throw new DomainConflictException(
                $"The correspondence is in the state '{State.ToWire()}' and cannot be recalled.");
        }

        return new CorrespondenceRecallCommand(
            Id,
            TenantId,
            Version,
            State.ToWire(),
            HolderUserId,
            CorrespondenceState.Draft.ToWire(),
            toUserId.Trim(),
            recalledAtUtc,
            Version + 1);
    }

    /// <summary>
    /// Moves the item to what the recall command carries.
    /// </summary>
    /// <remarks>
    /// The number of the item is not touched: it was taken once, on the submit, and it
    /// never changes afterwards — and the placeholder of the draft is what makes the
    /// submit of the recalled item yield the same number, so no second number of the
    /// sequence is burned.
    /// </remarks>
    public void ApplyRecall(CorrespondenceRecallCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        State = CorrespondenceState.Draft;
        HolderUserId = command.NewHolderUserId;
        UpdatedAtUtc = command.AtUtc;
        Version = command.NewVersion;
    }

    /// <summary>
    /// Records the opening of the item by its holder.
    /// </summary>
    /// <remarks>
    /// The version of the item is not touched: the opening of an item is not a change of
    /// the item, and the tag the caller sends back must not break because the item was
    /// opened.
    /// </remarks>
    public void MarkFirstView(DateTimeOffset viewedAtUtc)
    {
        if (FirstViewAtUtc is not null)
        {
            return;
        }

        FirstViewAtUtc = viewedAtUtc;
    }

    /// <summary>
    /// Applies the level that was asked for. A level that is lower than the one the item
    /// carries is ignored.
    /// </summary>
    public void ApplyRequestedClassification(CorrespondenceClassification requested, DateTimeOffset changedAtUtc)
    {
        var effective = Classification.Effective(requested);

        if (effective == Classification)
        {
            return;
        }

        Classification = effective;
        UpdatedAtUtc = changedAtUtc;
        Version++;
    }

    /// <summary>
    /// Hides the item: the flag goes up, and the state of the item does not change
    /// (Annex A, <c>Hide</c>).
    /// </summary>
    /// <remarks>
    /// The hidden box is a **flag** and not a state: the item keeps its state, its
    /// holder and its number, and it leaves the boxes of its holder for the hidden one.
    /// The moment the item comes back is optional: an item that is hidden without a
    /// moment stays hidden until it is restored by hand.
    /// </remarks>
    /// <param name="hiddenUntilUtc">When the item comes back by itself, when it may.</param>
    /// <param name="changedAtUtc">The moment of the change.</param>
    public void Hide(DateTimeOffset? hiddenUntilUtc, DateTimeOffset changedAtUtc)
    {
        if (IsHidden && HiddenUntilUtc == hiddenUntilUtc)
        {
            return;
        }

        IsHidden = true;
        HiddenUntilUtc = hiddenUntilUtc;
        UpdatedAtUtc = changedAtUtc;
        Version++;
    }

    /// <summary>
    /// Gives the item back: the flag goes down, and the state of the item does not change
    /// (Annex A, <c>Restore</c>).
    /// </summary>
    /// <remarks>
    /// The round of the scheduler restores the items whose moment has passed, and the
    /// holder restores an item by hand. Both are the same change: the item is in the
    /// boxes of its holder again.
    /// </remarks>
    /// <param name="changedAtUtc">The moment of the change.</param>
    public void Show(DateTimeOffset changedAtUtc)
    {
        if (!IsHidden && HiddenUntilUtc is null)
        {
            return;
        }

        IsHidden = false;
        HiddenUntilUtc = null;
        UpdatedAtUtc = changedAtUtc;
        Version++;
    }
}
