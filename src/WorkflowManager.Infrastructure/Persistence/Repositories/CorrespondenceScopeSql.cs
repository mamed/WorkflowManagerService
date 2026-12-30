using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// The values of the parameters of a statement of the platform.
/// </summary>
/// <remarks>
/// The parameters are numbered in the order they are added, and the number of a
/// parameter is the placeholder that carries it in the statement. A statement of the
/// platform never writes a value of the caller into the text of the statement: the
/// values travel as parameters, so a word that was looked for is never a part of the
/// statement.
/// </remarks>
internal sealed class SqlParameters
{
    private readonly List<object> _values = [];

    /// <summary>The values of the parameters, in the order they were added.</summary>
    public object[] Values => [.. _values];

    /// <summary>
    /// Adds a value and answers the placeholder that carries it.
    /// </summary>
    public int Add(object value)
    {
        _values.Add(value);

        return _values.Count - 1;
    }

    /// <summary>
    /// The placeholder that carries the value of a parameter in a statement.
    /// </summary>
    /// <remarks>
    /// The placeholder is built as a text and never written into the text of the
    /// statement by hand: a statement of the platform carries the values of the caller as
    /// parameters, and the number of a parameter is the only thing that names them.
    /// </remarks>
    public static string Placeholder(int index) => "{" + index + "}";
}

/// <summary>
/// The rule of the boxes of the caller, as a clause of a statement.
/// </summary>
/// <remarks>
/// The clause is built from the rule of the domain
/// (<see cref="CorrespondenceBoxRules"/>), so the search and the counts of the dashboard
/// see exactly the items the box of the caller holds — the items of another holder and
/// the items of another tenant are in no box of the caller, and they are in no answer
/// either.
/// </remarks>
internal static class CorrespondenceScopeSql
{
    /// <summary>
    /// The clause that says which items of the caller the statement reads.
    /// </summary>
    /// <param name="tenantIndex">The placeholder of the tenant.</param>
    /// <param name="userId">The caller whose boxes are read.</param>
    /// <param name="rules">The rules of the boxes the caller asked for.</param>
    /// <param name="parameters">The parameters of the statement.</param>
    public static string Build(
        int tenantIndex,
        string userId,
        IReadOnlyList<CorrespondenceVisibility> rules,
        SqlParameters parameters)
    {
        var userIndex = parameters.Add(userId);
        var parts = new List<string>();

        foreach (var rule in rules)
        {
            if (rule.IsMembershipBox)
            {
                // The two boxes that need a membership of their own hold the items of the
                // memberships of the caller, whatever the state of the items is.
                var typeIndex = parameters.Add(rule.MembershipType!.Value.ToWire());

                parts.Add(
                    $$"""
                      c."Id" IN (
                          SELECT m."CorrespondenceId"
                          FROM workflow_mgr.correspondence_memberships m
                          WHERE m."TenantId" = {{SqlParameters.Placeholder(tenantIndex)}}
                            AND m."UserId" = {{SqlParameters.Placeholder(userIndex)}}
                            AND m."MembershipType" = {{SqlParameters.Placeholder(typeIndex)}}
                      )
                      """);

                continue;
            }

            if (rule.States.Count == 0)
            {
                // A box that asks for the flag and not for a state holds the items of the
                // caller whatever their state is: the hidden box.
                var hiddenOnly =
                    rule.RequiresHidden
                        ? " AND c.\"IsHidden\""
                        : string.Empty;

                parts.Add(
                    $"""
                     c."HolderUserId" = {SqlParameters.Placeholder(userIndex)}
                     {hiddenOnly}
                     """);

                continue;
            }

            var stateIndices = rule.States
                .Select(state => parameters.Add(state.ToWire()))
                .ToArray();

            var states = string.Join(", ", stateIndices.Select(SqlParameters.Placeholder));

            var part =
                $$"""
                  c."HolderUserId" = {{SqlParameters.Placeholder(userIndex)}}
                  AND c."State" IN ({{states}})
                  """;

            if (rule.ExcludesHidden)
            {
                // The flag that hides an item belongs to its holder: the drafts, the
                // inbox and the sent do not hold a hidden item, and the archive does.
                part += " AND NOT c.\"IsHidden\"";
            }

            if (rule.RequiresHidden)
            {
                part += " AND c.\"IsHidden\"";
            }

            parts.Add(part);
        }

        return parts.Count == 0
            ? "FALSE"
            : $"({string.Join(" OR ", parts)})";
    }
}
