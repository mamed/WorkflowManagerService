namespace WorkflowManager.Core.DocumentTemplates;

/// <summary>
/// The state of a version of a template (D17).
/// </summary>
/// <remarks>
/// The versions are **append-only**: a version that is approved is immutable, and a
/// change creates the next version. A version is therefore born waiting for the
/// approval of somebody else, and it ends approved or refused.
/// <para>
/// The state that guards the rendering is this one and not the state of the template:
/// only a version that is <c>active</c> may be rendered, and the refusal of the render
/// is <c>TEMPLATE_NOT_APPROVED</c> (D17, M4-T6).
/// </para>
/// </remarks>
public enum DocumentTemplateVersionStatus
{
    /// <summary>The version waits for the approval of somebody else.</summary>
    PendingApproval = 0,

    /// <summary>The version is approved: it is immutable, and it may be rendered.</summary>
    Active = 1,

    /// <summary>The version was refused: it may not be rendered, and it stays with its reason.</summary>
    Refused = 2,
}

/// <summary>The names of the states of a version, as the contract of the CMS carries them.</summary>
public static class DocumentTemplateVersionStatuses
{
    /// <summary>The name of the state of a version that waits for the approval.</summary>
    public const string PendingApproval = "pending_approval";

    /// <summary>The name of the state of an approved version.</summary>
    public const string Active = "active";

    /// <summary>The name of the state of a refused version.</summary>
    public const string Refused = "refused";

    /// <summary>The name of the state, as the contract carries it.</summary>
    public static string ToWire(this DocumentTemplateVersionStatus status) =>
        status switch
        {
            DocumentTemplateVersionStatus.PendingApproval => PendingApproval,
            DocumentTemplateVersionStatus.Active => Active,
            DocumentTemplateVersionStatus.Refused => Refused,
            _ => throw new ArgumentOutOfRangeException(
                nameof(status),
                status,
                "The state of a version of a template is not known."),
        };

    /// <summary>Reads the state of a version out of the name the contract carries.</summary>
    public static bool TryParse(string? value, out DocumentTemplateVersionStatus status)
    {
        switch (value?.Trim())
        {
            case PendingApproval:
                status = DocumentTemplateVersionStatus.PendingApproval;
                return true;
            case Active:
                status = DocumentTemplateVersionStatus.Active;
                return true;
            case Refused:
                status = DocumentTemplateVersionStatus.Refused;
                return true;
            default:
                status = default;
                return false;
        }
    }
}
