namespace WorkflowManager.Core.DocumentTemplates;

/// <summary>
/// The refusals of the studio of the templates: the states that forbid what the caller
/// asks for.
/// </summary>
/// <remarks>
/// The exceptions of the domain carry no HTTP and no vocabulary of the wire: the
/// boundary of the platform turns them into an answer, and the answer carries the code
/// of the contract of the CMS (D17).
/// </remarks>
public sealed class TemplateContentChangedException : Exception
{
    /// <summary>The hash the caller sent.</summary>
    public string ExpectedSha256 { get; }

    /// <summary>The hash the template carries now.</summary>
    public string ActualSha256 { get; }

    /// <summary>Creates the refusal.</summary>
    public TemplateContentChangedException(string expectedSha256, string actualSha256)
        : base("The content of the template moved since it was read.")
    {
        ExpectedSha256 = expectedSha256;
        ActualSha256 = actualSha256;
    }
}

/// <summary>
/// The version of a template is not the one of its template: the request names a pair
/// that is not in the store.
/// </summary>
public sealed class TemplateVersionMismatchException : Exception
{
    /// <summary>Creates the refusal.</summary>
    public TemplateVersionMismatchException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// The name of a placeholder is not a name: the placeholders of a version are names, and
/// a name has a shape.
/// </summary>
public sealed class TemplatePlaceholderRefusedException : Exception
{
    /// <summary>The name that was refused.</summary>
    public string Placeholder { get; }

    /// <summary>Creates the refusal.</summary>
    public TemplatePlaceholderRefusedException(string message, string placeholder)
        : base(message)
    {
        Placeholder = placeholder;
    }
}

/// <summary>
/// The reason of a refusal is longer than the row that carries it: the reason is the
/// text of the officer, and a text that does not fit is refused at the boundary.
/// </summary>
public sealed class TemplateRefusalReasonRefusedException : Exception
{
    /// <summary>The length the reason had.</summary>
    public int Length { get; }

    /// <summary>The length that is allowed.</summary>
    public int MaxLength { get; }

    /// <summary>Creates the refusal.</summary>
    public TemplateRefusalReasonRefusedException(int length, int maxLength)
        : base($"The reason of a refusal is at most {maxLength} characters long.")
    {
        Length = length;
        MaxLength = maxLength;
    }
}

/// <summary>
/// The version that is rendered is not the version that may be rendered: only the
/// active version of an active template may be rendered (D17).
/// </summary>
/// <remarks>
/// The refusal is the code of the group of the templates of the contract of the web
/// client (<c>TEMPLATE_NOT_APPROVED</c>), and the boundary of the CMS translates it.
/// </remarks>
public sealed class TemplateNotApprovedException : Exception
{
    /// <summary>The version the caller asked for.</summary>
    public Guid VersionId { get; }

    /// <summary>Creates the refusal.</summary>
    public TemplateNotApprovedException(string message, Guid versionId)
        : base(message)
    {
        VersionId = versionId;
    }
}

/// <summary>
/// Another officer holds the lock of the document that is rendered: two officers do not
/// render the same document at the same moment (A-18).
/// </summary>
/// <remarks>
/// The refusal is a conflict with a code of its own
/// (<c>TEMPLATE_LOCK_CONFLICT</c>), and the boundary of the CMS translates it into the
/// conflict that the contract of the web client declares.
/// </remarks>
public sealed class TemplateLockConflictException : Exception
{
    /// <summary>The officer who holds the lock.</summary>
    public string HolderUserId { get; }

    /// <summary>The moment the lock is over.</summary>
    public DateTimeOffset? ExpiresAtUtc { get; }

    /// <summary>Creates the refusal.</summary>
    public TemplateLockConflictException(string message, string holderUserId, DateTimeOffset? expiresAtUtc)
        : base(message)
    {
        HolderUserId = holderUserId;
        ExpiresAtUtc = expiresAtUtc;
    }
}
