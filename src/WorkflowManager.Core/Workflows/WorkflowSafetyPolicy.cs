namespace WorkflowManager.Core.Workflows;

/// <summary>
/// The envelope of the frozen baseline (§2.1): the rule that a definition of a custom
/// workflow may not leave.
/// </summary>
/// <remarks>
/// The rule has two parts and they are both checked on the **same** definition: every
/// activity is one of the catalogue, and every expression the activities carry is one
/// the engine may read. A definition that passes both is handed to the engine and to
/// nothing else.
/// </remarks>
public static class WorkflowSafetyPolicy
{
    /// <summary>
    /// The sentence that says why the definition is not allowed, or null when it is.
    /// </summary>
    /// <remarks>
    /// The refusal names the activity and the reason: the operator reads which activity
    /// was the problem and not only that the definition was refused.
    /// </remarks>
    public static string? RefusalOf(IEnumerable<WorkflowActivity>? activities)
    {
        if (activities is null)
        {
            return null;
        }

        foreach (var activity in activities)
        {
            if (!WorkflowActivityCatalogue.IsAllowed(activity.Type))
            {
                return WorkflowActivityCatalogue.RefusalOf(activity.Type);
            }

            var expression = WorkflowExpressionPolicy.RefusalOf(activity.Expression);

            if (expression is not null)
            {
                return $"The activity '{activity.Name}' carries an expression that is not allowed: {expression}";
            }
        }

        return null;
    }

    /// <summary>
    /// The definition is one the platform may hand to the engine.
    /// </summary>
    public static bool IsAllowed(IEnumerable<WorkflowActivity>? activities) =>
        RefusalOf(activities) is null;
}
