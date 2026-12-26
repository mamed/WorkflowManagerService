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
    /// The activity, with its type and its name trimmed and its expression kept as it is.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The type or the name is empty, or one of them is longer than the contract allows.
    /// </exception>
    public static WorkflowActivity Create(string type, string name, string? expression = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (type.Trim().Length > TypeMaxLength)
        {
            throw new ArgumentException(
                $"The type of an activity is at most {TypeMaxLength} letters long.",
                nameof(type));
        }

        if (name.Trim().Length > NameMaxLength)
        {
            throw new ArgumentException(
                $"The name of an activity is at most {NameMaxLength} letters long.",
                nameof(name));
        }

        return new WorkflowActivity(type.Trim(), name.Trim(), expression);
    }
}
