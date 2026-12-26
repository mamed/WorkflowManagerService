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
public sealed record WorkflowActivity
{
    /// <summary>The longest type the catalogue may hold.</summary>
    public const int TypeMaxLength = 64;

    /// <summary>The longest name an activity may carry.</summary>
    public const int NameMaxLength = 64;

    /// <summary>The type of the activity.</summary>
    public string Type { get; }

    /// <summary>The name of the activity.</summary>
    public string Name { get; }

    /// <summary>The expression of the activity, when it carries one.</summary>
    public string? Expression { get; }

    /// <summary>
    /// An activity, with its type and its name trimmed and its expression kept as it is.
    /// </summary>
    /// <remarks>
    /// The constructor checks the shape of the activity, so an activity that the domain
    /// says is impossible cannot be built at all: the rule lives in the type and not
    /// only in the factory that writes it.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The type or the name is empty, or one of them is longer than the contract allows.
    /// </exception>
    public WorkflowActivity(string type, string name, string? expression = null)
    {
        var refusal = RefusalOf(type, name);

        if (refusal is not null)
        {
            throw new ArgumentException(refusal, nameof(type));
        }

        Type = type.Trim();
        Name = name.Trim();
        Expression = expression;
    }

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
    public static WorkflowActivity Create(string type, string name, string? expression = null) =>
        new(type, name, expression);
}
