using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The values the callers send, and the refusals of the ones the platform does not know.
/// </summary>
/// <remarks>
/// The boundary validates every value it reads: a kind, an effect or a subject type that
/// the platform does not know is refused with a <c>400</c>, and it is not turned into a
/// default. A client that sends <c>effect: "denied"</c> would otherwise get a rule
/// that allows — the wrong direction of error in a deny-overrides model.
/// </remarks>
public static class AdminInputs
{
    /// <summary>
    /// The kind of a record of the administration; null asks for both, and a kind that
    /// the platform does not know is refused.
    /// </summary>
    public static SubjectType? ParseKind(string? kind, string field = "kind")
    {
        if (kind is null)
        {
            return null;
        }

        return kind.Trim().ToLowerInvariant() switch
        {
            "user" => SubjectType.User,
            "group" => SubjectType.Group,
            _ => throw Refused(field, kind, "a user or a group"),
        };
    }

    /// <summary>
    /// The kind of a record of the administration, when the caller has to name one.
    /// </summary>
    public static SubjectType ParseRequiredKind(string? kind, string field = "kind") =>
        ParseKind(kind, field)
        ?? throw Refused(field, kind ?? string.Empty, "a user or a group");

    /// <summary>The effect of a rule of the deny-overrides.</summary>
    public static AclEffect ParseEffect(string? effect, string field = "effect") =>
        effect?.Trim().ToLowerInvariant() switch
        {
            "allow" => AclEffect.Allow,
            "deny" => AclEffect.Deny,
            _ => throw Refused(field, effect ?? string.Empty, "allow or deny"),
        };

    /// <summary>The subject a rule of the deny-overrides is about.</summary>
    public static SubjectType ParseSubjectType(string? subjectType, string field = "subject_type") =>
        subjectType?.Trim().ToLowerInvariant() switch
        {
            "user" => SubjectType.User,
            "group" => SubjectType.Group,
            "role" => SubjectType.SystemRole,
            _ => throw Refused(field, subjectType ?? string.Empty, "a user, a group or a role"),
        };

    /// <summary>
    /// The refusal of a value the platform does not know.
    /// </summary>
    private static ValidationException Refused(string field, string value, string expected) =>
        new(
        [
            new ValidationFailure(field, $"The value '{value}' is not one the platform knows: it is {expected}."),
        ]);
}
