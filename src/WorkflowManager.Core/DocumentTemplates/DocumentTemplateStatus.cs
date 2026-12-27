namespace WorkflowManager.Core.DocumentTemplates;

/// <summary>
/// The state of a template of a document (D17).
/// </summary>
/// <remarks>
/// The words are the ones of the state machine of the definitions of the workflows
/// (<c>draft</c>, <c>pending_approval</c>, <c>active</c>, <c>deprecated</c>): the studio
/// of the templates and the studio of the workflows are two studios of the same house,
/// and a reader that knows one knows the other.
/// <para>
/// The state of the **template** is a label the caller may set — a template that is
/// retired is <c>deprecated</c> — and the state that guards the rendering is the state
/// of its **version**: only a version that is <c>active</c> may be rendered (D17).
/// </para>
/// </remarks>
public enum DocumentTemplateStatus
{
    /// <summary>The template waits for its first version.</summary>
    Draft = 0,

    /// <summary>A version of the template waits for the approval of somebody else.</summary>
    PendingApproval = 1,

    /// <summary>The template has a version that may be rendered.</summary>
    Active = 2,

    /// <summary>The template is retired: it is never deleted, and it is never rendered again.</summary>
    Deprecated = 3,
}

/// <summary>The names of the states of a template, as the contract of the CMS carries them.</summary>
public static class DocumentTemplateStatuses
{
    /// <summary>The name of the state of a template that waits for its first version.</summary>
    public const string Draft = "draft";

    /// <summary>The name of the state of a template whose version waits for the approval.</summary>
    public const string PendingApproval = "pending_approval";

    /// <summary>The name of the state of a template that has a version to render.</summary>
    public const string Active = "active";

    /// <summary>The name of the state of a retired template.</summary>
    public const string Deprecated = "deprecated";

    /// <summary>The name of the state, as the contract carries it.</summary>
    public static string ToWire(this DocumentTemplateStatus status) =>
        status switch
        {
            DocumentTemplateStatus.Draft => Draft,
            DocumentTemplateStatus.PendingApproval => PendingApproval,
            DocumentTemplateStatus.Active => Active,
            DocumentTemplateStatus.Deprecated => Deprecated,
            _ => throw new ArgumentOutOfRangeException(
                nameof(status),
                status,
                "The state of a template is not known."),
        };

    /// <summary>Reads the state of a template out of the name the contract carries.</summary>
    public static bool TryParse(string? value, out DocumentTemplateStatus status)
    {
        switch (value?.Trim())
        {
            case Draft:
                status = DocumentTemplateStatus.Draft;
                return true;
            case PendingApproval:
                status = DocumentTemplateStatus.PendingApproval;
                return true;
            case Active:
                status = DocumentTemplateStatus.Active;
                return true;
            case Deprecated:
                status = DocumentTemplateStatus.Deprecated;
                return true;
            default:
                status = default;
                return false;
        }
    }
}
