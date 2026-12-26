namespace WorkflowManager.Core.Workflows;

/// <summary>
/// One activity of a definition of a custom workflow.
/// </summary>
/// <remarks>
/// An activity is a **type** out of the catalogue and a name of its own. The expression
/// is optional, and it is the only place where the definition may carry code: the
/// expression is read by the rule of the expressions (<see cref="WorkflowExpressionPolicy"/>),
/// and an expression that is not whitelisted is refused.
/// </remarks>
public sealed record WorkflowActivity(string Type, string Name, string? Expression = null)
{
    /// <summary>The longest type the catalogue may hold.</summary>
    public const int TypeMaxLength = 64;

    /// <summary>The longest name an activity may carry.</summary>
    public const int NameMaxLength = 64;

    /// <summary>
    /// The sentence that says why the activity may not be written, or null when it may.
    /// </summary>
    /// <remarks>
    /// The rule of the shape of an activity lives here and nowhere else: the factory that
    /// writes one and the validation of the requests that carry one read it, so the
    /// aggregate can never hold an activity the domain says is impossible.
    /// </remarks>
    /// <param name="type">The type of the activity.</param>
    /// <param name="name">The name of the activity.</param>
    public static string? RefusalOf(string? type, string? name)
    {
        if (string.IsNullOrWhiteSpace(type))
        {
            return "The type of an activity is required.";
        }

        if (type.Trim().Length > TypeMaxLength)
        {
            return $"The type of an activity is at most {TypeMaxLength} letters long.";
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return "The name of an activity is required.";
        }

        if (name.Trim().Length > NameMaxLength)
        {
            return $"The name of an activity is at most {NameMaxLength} letters long.";
        }

        return null;
    }

    /// <summary>
    /// The activity, with its type and its name trimmed and its expression kept as it is.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The type or the name is empty, or one of them is longer than the contract allows.
    /// </exception>
    public static WorkflowActivity Create(string type, string name, string? expression = null)
    {
        var refusal = RefusalOf(type, name);

        if (refusal is not null)
        {
            throw new ArgumentException(refusal, nameof(type));
        }

        return new WorkflowActivity(type.Trim(), name.Trim(), expression);
    }
}
