namespace WorkflowManager.Core.Workflows;

/// <summary>
/// An activity of a definition as it comes in: the type, the name and the expression,
/// before the domain has read it.
/// </summary>
/// <remarks>
/// The shape of an activity is the same on the wire and in the domain, and the **rule**
/// that reads it lives in one place (<see cref="WorkflowActivity.RefusalOf"/>): a request
/// that carries an activity the domain would refuse is refused by the validation of the
/// request, and the aggregate never holds one that it should not.
/// </remarks>
/// <param name="Type">The type of the activity.</param>
/// <param name="Name">The name of the activity.</param>
/// <param name="Expression">The expression of the activity, when it carries one.</param>
public sealed record WorkflowActivitySpec(string? Type, string? Name, string? Expression = null)
{
    /// <summary>
    /// The activity, as the domain holds it.
    /// </summary>
    /// <remarks>
    /// The type and the name are trimmed, and the expression is kept as it is: the hash of
    /// the content of a definition is computed over the trimmed values, so two requests
    /// that mean the same thing have the same hash.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The type or the name is empty, or one of them is longer than the contract allows.
    /// </exception>
    public WorkflowActivity ToActivity() =>
        WorkflowActivity.Create(Type!, Name!, Expression);
}
