using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// The fields of a record of the administration that belong to one kind of record and
/// not to the other.
/// </summary>
/// <remarks>
/// A group holds no roles of its own, it is never disabled and it is described; a user
/// holds no members of its own, it has no description and it may be disabled. The rules
/// live in one place, so the create and the change refuse the same field with the same
/// sentence.
/// <para>
/// The name of a refused field is the name of the property the caller wrote — it is
/// written down and not taken with <c>nameof</c>, because the rules are shared by the
/// create and by the change and the property of each of them carries the name in its
/// own right.
/// </para>
/// </remarks>
internal static class AdminSubjectRules
{
    /// <summary>
    /// The fields a create carries that the kind of record the caller named does not
    /// hold.
    /// </summary>
    public static IEnumerable<ValidationFailure> CheckCreate(
        SubjectType kind,
        IReadOnlyCollection<string> roles,
        IReadOnlyCollection<string> members,
        string? description)
    {
        if (kind == SubjectType.Group && roles.Count > 0)
        {
            yield return new ValidationFailure("Roles", "A group holds no roles of its own.");
        }

        if (kind == SubjectType.User && members.Count > 0)
        {
            yield return new ValidationFailure("Members", "A user holds no members of its own.");
        }

        if (kind == SubjectType.User && description is not null)
        {
            yield return new ValidationFailure("Description", "A user has no description: the description belongs to the group.");
        }
    }

    /// <summary>
    /// The fields a change carries that the kind of record it changes does not hold.
    /// </summary>
    public static IEnumerable<ValidationFailure> CheckUpdate(
        SubjectType kind,
        IReadOnlyList<string>? roles,
        IReadOnlyList<string>? members,
        bool? enabled,
        string? description)
    {
        if (kind == SubjectType.User)
        {
            if (members is not null)
            {
                yield return new ValidationFailure("Members", "A user holds no members of its own.");
            }

            if (description is not null)
            {
                yield return new ValidationFailure("Description", "A user has no description: the description belongs to the group.");
            }

            yield break;
        }

        if (roles is not null)
        {
            yield return new ValidationFailure("Roles", "A group holds no roles of its own and it is never disabled.");
        }

        if (enabled is not null)
        {
            yield return new ValidationFailure("Enabled", "A group is never disabled: the group is there or it is not.");
        }
    }

    /// <summary>
    /// Refuses a change that carries a field the kind of record it changes does not
    /// hold.
    /// </summary>
    public static void EnsureUpdateIsValid(SubjectType kind, UpdateAdminSubjectRequest request)
    {
        var failures = CheckUpdate(
            kind,
            request.Roles,
            request.Members,
            request.Enabled,
            request.Description).ToArray();

        if (failures.Length > 0)
        {
            throw new ValidationException(failures);
        }
    }
}
